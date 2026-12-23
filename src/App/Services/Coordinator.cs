using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Threading;
using EntityVerticalTaskbar.App.Interop;
using EntityVerticalTaskbar.App.Views;
using EntityVerticalTaskbar.Core;

namespace EntityVerticalTaskbar.App.Services;

/// <summary>Owns the plan: native bars (via registry settings), custom appbars, hiding the native bar behind them, tint, restore.</summary>
public sealed class Coordinator : IDisposable
{
    readonly SettingsStore _store;
    readonly RegistryStore _reg = new();
    readonly HwndSource _msg;
    readonly int _taskbarCreated = Native.RegisterWindowMessage("TaskbarCreated");
    readonly DispatcherTimer _debounce = new() { Interval = TimeSpan.FromMilliseconds(500) };
    readonly DispatcherTimer _tintTimer = new() { Interval = TimeSpan.FromSeconds(30) };
    readonly Dictionary<string, (AppBarWindow Bar, string Key)> _bars = [];
    readonly DispatcherTimer _hideTimer = new() { Interval = TimeSpan.FromMilliseconds(500) };
    HashSet<nint> _hiddenOn = [];
    readonly RunState _state;
    public AppSettings Settings { get; }
    public FeatureEngine Engine { get; }
    public WindowTracker Tracker { get; } = new();
    public RegistryWatcher Watcher { get; } = new();
    public IReadOnlyList<DetectedTool> Tools { get; private set; } = [];
    public List<MonitorInfo> Monitors { get; private set; } = [];
    public IEnumerable<AppBarWindow> Bars => _bars.Values.Select(b => b.Bar);
    public bool Paused { get; private set; }
    public string? SmokeMonitor { get; set; }
    public event Action? Updated;
    public event Action? SettingsRequested, ExitRequested;

    public Coordinator(SettingsStore store, AppSettings settings, RunState state)
    {
        _store = store; Settings = settings; _state = state;
        Engine = new FeatureEngine(_reg, settings, new ThemeBroadcaster());
        _msg = new HwndSource(new HwndSourceParameters("EntityVT.Coordinator") { WindowStyle = unchecked((int)0x80000000), Width = 0, Height = 0 });
        _msg.AddHook(Hook);
        Native.WTSRegisterSessionNotification(_msg.Handle, 0);
        _debounce.Tick += (_, _) => { _debounce.Stop(); Apply(); };
        // Explorer shows its taskbar again on its own (restart, Start menu, display changes).
        _hideTimer.Tick += (_, _) => NativeBars.Show(_hiddenOn);
        _tintTimer.Tick += (_, _) => NativeTint.Apply(Monitors, Settings);
        Watcher.Changed += () => { Engine.ReapplyManaged(); Refresh(); NativeTint.Apply(Monitors, Settings); Updated?.Invoke(); };
    }

    public bool NativeBlocked => Tools.Count > 0;
    public bool NativeSupported => !NativeBlocked && (Engine.Read(FeatureTable.Get("position")) is not null || Settings.NativePositionSupported == true);

    void Refresh()
    {
        Tools = CoexistenceProbe.Run();
        Engine.BlockedFeatures = Tools.SelectMany(t => t.AffectedFeatures).ToHashSet();
    }

    nint Hook(nint hwnd, int msg, nint w, nint l, ref bool handled)
    {
        if (msg == Native.WM_DISPLAYCHANGE || msg == Native.WM_DPICHANGED || msg == _taskbarCreated
            || (msg == Native.WM_POWERBROADCAST && (int)w == Native.PBT_APMRESUMEAUTOMATIC)
            || (msg == Native.WM_WTSSESSION_CHANGE && (int)w == Native.WTS_SESSION_UNLOCK)) Kick();
        return 0;
    }

    void Kick() { _debounce.Stop(); _debounce.Start(); }

    public void Save() => _store.Save(Settings);

    public void Start() { Refresh(); Engine.ApplyAllManaged(); TrayIcons.Reapply(Settings); Apply(); _tintTimer.Start(); }

    MonitorWish Wish(MonitorInfo m)
    {
        Settings.Monitors.TryGetValue(m.Id, out var p);
        var wantsCustom = p is not null && p.Features.TryGetValue("bar.enabled", out var s) && s is { Managed: true, Value: 1 };
        var nativeEdge = (Edge)Engine.Effective(FeatureTable.Get("position"));
        var edge = wantsCustom ? BarConfig.From(p).Edge : nativeEdge;
        return new(m.Id, m.Primary, edge, wantsCustom);
    }

    public Plan CurrentPlan { get; private set; } = new(Edge.Bottom, false, []);

    public void Apply()
    {
        if (Paused) return;
        Monitors = Displays.Enumerate();
        if (Monitors.Count == 0) return;
        foreach (var m in Monitors) Settings.Profile(m.Id).Name = m.Name;
        CurrentPlan = SmokeMonitor is not null
            ? new Plan(Edge.Bottom, false, [new MonitorPlan(SmokeMonitor, BarKind.Custom, Edge.Top, false)])
            : Planner.Build(Monitors.Select(Wish).ToList(), NativeSupported, Settings.CustomEverywhere);

        var customNeeded = CurrentPlan.Monitors.Any(p => p.Kind == BarKind.Custom && !Monitors.First(m => m.Id == p.Id).Primary);
        var multi = FeatureTable.Get("multi-display");
        if (SmokeMonitor is null && NativeSupported && customNeeded && Monitors.Count > 1 && Engine.Read(multi) != 0) Engine.Apply(multi, 0);

        HideNative(CurrentPlan.Monitors);

        var wanted = new Dictionary<string, (MonitorInfo Mon, BarConfig Cfg)>();
        foreach (var p in CurrentPlan.Monitors.Where(p => p.Kind == BarKind.Custom))
        {
            var m = Monitors.First(x => x.Id == p.Id);
            Settings.Monitors.TryGetValue(m.Id, out var prof);
            wanted[m.Id] = (m, BarConfig.From(prof, p.Edge));
        }
        foreach (var id in _bars.Keys.Except(wanted.Keys).ToList()) Remove(id);
        foreach (var (id, (m, cfg)) in wanted)
        {
            var key = $"{cfg}|{m.Bounds.Left},{m.Bounds.Top},{m.Bounds.Width},{m.Bounds.Height}|{m.Dpi}|{m.Handle}";
            if (_bars.TryGetValue(id, out var cur) && cur.Key == key) continue;
            if (cur.Bar is not null) Remove(id);
            var bar = new AppBarWindow(m, cfg, Tracker, Monitors)
            {
                ThicknessChosen = t => SetThickness(id, t),
                SettingsRequested = () => SettingsRequested?.Invoke(),
                PauseRequested = Pause,
                ExitRequested = () => ExitRequested?.Invoke(),
            };
            bar.Show();
            _bars[id] = (bar, key);
        }
        NativeTint.Apply(Monitors, Settings);
        _state.Dirty = true; _state.Save();
        Updated?.Invoke();
    }

    void Remove(string id)
    {
        var (bar, _) = _bars[id];
        bar.Unregister(); bar.Close(); _bars.Remove(id);
    }

    void SetThickness(string monitorId, int value)
    {
        Settings.Profile(monitorId).Features["bar.thickness"] = new() { Managed = true, Value = value };
        Save(); Apply();
    }

    void HideNative(IReadOnlyList<MonitorPlan> plan)
    {
        _hiddenOn = plan.Where(p => p.HideNative).Select(p => Monitors.First(m => m.Id == p.Id).Handle).ToHashSet();
        // Auto-hide is one switch for every native bar, so it follows the primary monitor; it releases the reserved space.
        if (Monitors.Any(m => m.Primary && _hiddenOn.Contains(m.Handle))) AutoHideNative(); else RestoreAutoHide(_state);
        if (_hiddenOn.Count > 0)
        {
            _state.NativeHidden = true; _state.Save();
            NativeBars.Show(_hiddenOn); _hideTimer.Start();
        }
        else ShowNative(_state);
    }

    void AutoHideNative()
    {
        var abd = TrayData();
        var cur = (int)Native.SHAppBarMessage(Native.ABM_GETSTATE, ref abd);
        if (!_state.NativeAutoHideChanged)
        {
            _state.NativeAutoHideOriginal = (cur & Native.ABS_AUTOHIDE) != 0;
            _state.NativeAutoHideChanged = true; _state.Save();
        }
        if ((cur & Native.ABS_AUTOHIDE) != 0) return;
        abd.lParam = cur | Native.ABS_AUTOHIDE;
        Native.SHAppBarMessage(Native.ABM_SETSTATE, ref abd);
    }

    static APPBARDATA TrayData() => new() { cbSize = Marshal.SizeOf<APPBARDATA>(), hWnd = Native.FindWindow("Shell_TrayWnd", null) };

    static void RestoreAutoHide(RunState st)
    {
        if (!st.NativeAutoHideChanged) return;
        var abd = TrayData();
        var cur = (int)Native.SHAppBarMessage(Native.ABM_GETSTATE, ref abd);
        abd.lParam = st.NativeAutoHideOriginal ? cur | Native.ABS_AUTOHIDE : cur & ~Native.ABS_AUTOHIDE;
        Native.SHAppBarMessage(Native.ABM_SETSTATE, ref abd);
        st.NativeAutoHideChanged = false; st.Save();
    }

    static void ShowNative(RunState st)
    {
        if (!st.NativeHidden) return;
        NativeBars.Show(new HashSet<nint>());
        st.NativeHidden = false; st.Save();
    }

    void RestoreNative()
    {
        _hideTimer.Stop();
        ShowNative(_state); RestoreAutoHide(_state);
    }

    /// <summary>Removes bars and restores native state without exiting.</summary>
    public void Pause() { Paused = true; RemoveAll(); NativeTint.Clear(); RestoreNative(); Engine.Suspend(); TrayIcons.Suspend(Settings); Updated?.Invoke(); }
    public void Resume() { Paused = false; Engine.ApplyAllManaged(); TrayIcons.Reapply(Settings); Apply(); }

    void RemoveAll() { foreach (var id in _bars.Keys.ToList()) Remove(id); }

    /// <summary>Puts back every native value Windows had before the app touched it.</summary>
    public void RestoreEverything(bool windowsDefaults = false)
    {
        Engine.RestoreAll(windowsDefaults);
        TrayIcons.RestoreAll(Settings, windowsDefaults);
        foreach (var p in Settings.Monitors.Values) p.Features.Clear();
        Settings.CustomEverywhere = false;
        Save(); Apply();
    }

    /// <summary>Consented behaviour probe: moves the native bar to another edge, checks it moved, puts it back.</summary>
    public async Task<bool> ProbeNativeAsync()
    {
        if (NativeBlocked) return false;
        var f = FeatureTable.Get("position");
        var orig = Engine.Read(f);
        var cur = orig ?? 3;
        var h = Native.FindWindow("Shell_TrayWnd", null);
        if (h == 0) return false;
        Native.GetWindowRect(h, out var before);
        _reg.SetDword(f.Path!, f.Name!, cur == 1 ? 3 : 1);
        await Task.Delay(2000);
        h = Native.FindWindow("Shell_TrayWnd", null);
        Native.GetWindowRect(h, out var after);
        var moved = before.Top != after.Top || before.Left != after.Left || before.Right != after.Right;
        if (orig is int o) _reg.SetDword(f.Path!, f.Name!, o); else _reg.Delete(f.Path!, f.Name!);
        Settings.NativePositionSupported = moved; Save();
        return moved;
    }

    public void Dispose()
    {
        _debounce.Stop(); _tintTimer.Stop();
        RemoveAll(); NativeTint.Clear(); RestoreNative();
        if (Settings.RestoreOnExit) { Engine.Suspend(); TrayIcons.Suspend(Settings); }
        Save();
        _state.Dirty = false; _state.Save();
        Watcher.Dispose(); Tracker.Dispose();
        Native.WTSUnRegisterSessionNotification(_msg.Handle);
        _msg.Dispose();
    }

    /// <summary>Recovery after a crash or the uninstaller's --restore: the same restore path without any UI.</summary>
    public static void RestoreFromDisk(SettingsStore store)
    {
        var s = store.Load(); var st = RunState.Load();
        new FeatureEngine(new RegistryStore(), s, new ThemeBroadcaster()).RestoreAll();
        TrayIcons.RestoreAll(s, false);
        ShowNative(st); RestoreAutoHide(st);
        store.Save(s);
        st.Dirty = false; st.Save();
    }
}

public static class TrayIcons
{
    const string Root = @"Control Panel\NotifyIconSettings";
    public sealed record Item(string Key, string Name, bool Promoted);

    public static List<Item> List()
    {
        var r = new List<Item>();
        using var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(Root);
        if (k is null) return r;
        foreach (var n in k.GetSubKeyNames())
        {
            using var sk = k.OpenSubKey(n);
            var exe = sk?.GetValue("ExecutablePath") as string ?? n;
            r.Add(new(n, Path.GetFileName(exe.Replace("{", "").Replace("}", "")), sk?.GetValue("IsPromoted") is 1));
        }
        return r.OrderBy(i => i.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    public static void Set(AppSettings s, string key, bool promoted)
    {
        var st = s.State("tray:" + key);
        using var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey($@"{Root}\{key}", true);
        if (k is null) return;
        if (!st.HasSavedOriginal) { st.SavedOriginal = k.GetValue("IsPromoted") as int?; st.HasSavedOriginal = true; }
        st.Managed = true; st.Value = promoted ? 1 : 0;
        k.SetValue("IsPromoted", promoted ? 1 : 0, Microsoft.Win32.RegistryValueKind.DWord);
    }

    public static void RestoreAll(AppSettings s, bool windowsDefault)
    {
        foreach (var (id, st) in s.Features.Where(f => f.Key.StartsWith("tray:", StringComparison.Ordinal)).ToList())
        {
            using var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey($@"{Root}\{id[5..]}", true);
            if (k is not null)
            {
                if (!windowsDefault && st.HasSavedOriginal && st.SavedOriginal is int v) k.SetValue("IsPromoted", v, Microsoft.Win32.RegistryValueKind.DWord);
                else k.DeleteValue("IsPromoted", false);
            }
            s.Features.Remove(id);
        }
    }

    public static void Suspend(AppSettings s)
    {
        foreach (var (id, st) in s.Features.Where(f => f.Key.StartsWith("tray:", StringComparison.Ordinal)))
        {
            using var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey($@"{Root}\{id[5..]}", true);
            if (st.HasSavedOriginal && st.SavedOriginal is int v) k?.SetValue("IsPromoted", v, Microsoft.Win32.RegistryValueKind.DWord); else k?.DeleteValue("IsPromoted", false);
        }
    }

    public static void Reapply(AppSettings s)
    {
        foreach (var (id, st) in s.Features.Where(f => f.Key.StartsWith("tray:", StringComparison.Ordinal) && f.Value.Value is not null))
        {
            using var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey($@"{Root}\{id[5..]}", true);
            k?.SetValue("IsPromoted", st.Value!.Value, Microsoft.Win32.RegistryValueKind.DWord);
        }
    }

    public static void Restore(AppSettings s, string key) => RestoreOne(s, key);
    static void RestoreOne(AppSettings s, string key)
    {
        var id = "tray:" + key;
        if (!s.Features.TryGetValue(id, out var st)) return;
        using var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey($@"{Root}\{key}", true);
        if (st.HasSavedOriginal && st.SavedOriginal is int v) k?.SetValue("IsPromoted", v, Microsoft.Win32.RegistryValueKind.DWord); else k?.DeleteValue("IsPromoted", false);
        s.Features.Remove(id);
    }
}
