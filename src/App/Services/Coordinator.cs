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
    bool _autoHideWanted;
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
        Engine = new FeatureEngine(_reg, settings, new ThemeBroadcaster()) { Lent = state.Lent };
        _msg = new HwndSource(new HwndSourceParameters("EntityVT.Coordinator") { WindowStyle = unchecked((int)0x80000000), Width = 0, Height = 0 });
        _msg.AddHook(Hook);
        Native.WTSRegisterSessionNotification(_msg.Handle, 0);
        _debounce.Tick += (_, _) => { _debounce.Stop(); Apply(); };
        // Explorer shows its taskbar again on its own (restart, Start menu, display changes).
        _hideTimer.Tick += (_, _) => { NativeBars.Show(_hiddenOn); if (_autoHideWanted) AutoHideNative(); };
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
        // Explorer can still show a second taskbar with "all displays" off, and drops it on the next layout change.
        if (!_state.NativeHidden && Engine.Read(Multi) == 0 && Native.FindWindow("Shell_SecondaryTrayWnd", null) != 0)
        { _state.SecondaryShownWhileOff = true; _state.Save(); }
        if (SmokeMonitor is null && NativeSupported && customNeeded && Monitors.Count > 1) Engine.Borrow(Multi, 0, _state.Save);
        else Engine.Return(Multi, _state.Save);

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
        _autoHideWanted = Monitors.Any(m => m.Primary && _hiddenOn.Contains(m.Handle));
        if (_autoHideWanted)
        {
            // Windows only auto-hides a bottom taskbar, so borrow the position while our bar replaces it.
            if (Engine.Read(Position) is not null) Engine.Borrow(Position, (int)Edge.Bottom, _state.Save);
            AutoHideNative();
        }
        else { RestoreAutoHide(_state); Engine.Return(Position, _state.Save); }
        if (_hiddenOn.Count > 0)
        {
            _state.NativeHidden = true; _state.Save();
            NativeBars.Show(_hiddenOn); _hideTimer.Start();
        }
        else { _hideTimer.Stop(); ShowNative(_state); }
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
        _hideTimer.Stop(); _autoHideWanted = false;
        ReturnNative(_state, Engine);
    }

    static FeatureDef Position => FeatureTable.Get("position");
    static FeatureDef Multi => FeatureTable.Get("multi-display");

    /// <summary>Shows the native bars and gives back auto-hide, position and "all displays" as they were.</summary>
    public static void ReturnNative(RunState st, FeatureEngine engine)
    {
        ShowNative(st); RestoreAutoHide(st);
        if (st.Lent.Count > 0)
        {
            engine.Return(Position, st.Save); engine.Return(Multi, st.Save);
            NotifyTray();
        }
        if (!st.SecondaryShownWhileOff) return;
        Thread.Sleep(1500); // let Explorer finish the layout change before looking
        if (engine.Read(Multi) == 0 && Native.FindWindow("Shell_SecondaryTrayWnd", null) == 0)
        {
            var reg = new RegistryStore();
            try
            {
                reg.SetDword(Multi.Path!, Multi.Name!, 1); NotifyTray();
                for (var i = 0; i < 50 && Native.FindWindow("Shell_SecondaryTrayWnd", null) == 0; i++) Thread.Sleep(100);
                Thread.Sleep(1500);
            }
            finally { reg.SetDword(Multi.Path!, Multi.Name!, 0); } // no notify: the bar stays, as we found it
        }
        st.SecondaryShownWhileOff = false; st.Save();
    }

    static void NotifyTray() => Native.SendMessageTimeout(0xFFFF, Native.WM_SETTINGCHANGE, 0, "TraySettings", 2, 1000, out _);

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
        if (!Refusal.Try(() => _reg.SetDword(f.Path!, f.Name!, cur == 1 ? 3 : 1))) return false;
        await Task.Delay(2000);
        h = Native.FindWindow("Shell_TrayWnd", null);
        Native.GetWindowRect(h, out var after);
        var moved = before.Top != after.Top || before.Left != after.Left || before.Right != after.Right;
        Refusal.Try(() => { if (orig is int o) _reg.SetDword(f.Path!, f.Name!, o); else _reg.Delete(f.Path!, f.Name!); });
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
        var engine = new FeatureEngine(new RegistryStore(), s, new ThemeBroadcaster()) { Lent = st.Lent };
        ReturnNative(st, engine);
        engine.RestoreAll();
        TrayIcons.RestoreAll(s, false);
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

    public static bool Set(AppSettings s, string key, bool promoted) => Refusal.Try(() => SetCore(s, key, promoted));

    static void SetCore(AppSettings s, string key, bool promoted)
    {
        var st = s.State("tray:" + key);
        using var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey($@"{Root}\{key}", true);
        if (k is null) return;
        if (!st.HasSavedOriginal) { st.SavedOriginal = k.GetValue("IsPromoted") as int?; st.HasSavedOriginal = true; }
        k.SetValue("IsPromoted", promoted ? 1 : 0, Microsoft.Win32.RegistryValueKind.DWord);
        st.Managed = true; st.Value = promoted ? 1 : 0;
    }

    public static void RestoreAll(AppSettings s, bool windowsDefault)
    {
        foreach (var (id, st) in s.Features.Where(f => f.Key.StartsWith("tray:", StringComparison.Ordinal)).ToList())
        {
            Put(id[5..], !windowsDefault && st.HasSavedOriginal ? st.SavedOriginal : null);
            s.Features.Remove(id);
        }
    }

    public static void Suspend(AppSettings s)
    {
        foreach (var (id, st) in s.Features.Where(f => f.Key.StartsWith("tray:", StringComparison.Ordinal)))
        {
            Put(id[5..], st.HasSavedOriginal ? st.SavedOriginal : null);
        }
    }

    public static void Reapply(AppSettings s)
    {
        foreach (var (id, st) in s.Features.Where(f => f.Key.StartsWith("tray:", StringComparison.Ordinal) && f.Value.Value is not null))
            Put(id[5..], st.Value);
    }

    static void Put(string key, int? value) => Refusal.Try(() =>
    {
        using var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey($@"{Root}\{key}", true);
        if (value is int v) k?.SetValue("IsPromoted", v, Microsoft.Win32.RegistryValueKind.DWord); else k?.DeleteValue("IsPromoted", false);
    });
}
