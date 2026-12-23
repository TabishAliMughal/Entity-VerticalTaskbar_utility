using System.Diagnostics;
using EntityVerticalTaskbar.App.Interop;
using EntityVerticalTaskbar.Core;
using Microsoft.Win32;

namespace EntityVerticalTaskbar.App.Services;

public sealed class RegistryStore : IRegistryStore
{
    public int? GetDword(string path, string name)
    {
        using var k = Registry.CurrentUser.OpenSubKey(path);
        return k?.GetValue(name) is int v ? v : null;
    }
    public void SetDword(string path, string name, int value)
    {
        using var k = Registry.CurrentUser.CreateSubKey(path);
        k.SetValue(name, value, RegistryValueKind.DWord);
    }
    public void Delete(string path, string name)
    {
        using var k = Registry.CurrentUser.OpenSubKey(path, true);
        k?.DeleteValue(name, false);
    }
}

public sealed class ThemeBroadcaster : IThemeBroadcaster
{
    public void Broadcast() => Native.SendMessageTimeout(0xFFFF, Native.WM_SETTINGCHANGE, 0, "ImmersiveColorSet", 2, 1000, out _);
}

public static class Paths
{
    public static string Data { get; private set; } = "";
    public static bool Portable { get; private set; }
    public static string Settings => Path.Combine(Data, "settings.json");
    public static string State => Path.Combine(Data, "state.json");

    public static void Init()
    {
        Portable = File.Exists(Path.Combine(AppContext.BaseDirectory, "portable.flag"));
        Data = Environment.GetEnvironmentVariable("EVT_DATA") is { Length: > 0 } o ? o : Portable ? Path.Combine(AppContext.BaseDirectory, "data")
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "EntityVerticalTaskbar");
        Directory.CreateDirectory(Data);
    }
}

public sealed record MonitorInfo(string Id, string Name, nint Handle, RECT Bounds, RECT Work, uint Dpi, bool Primary)
{
    public double Scale => Dpi / 96.0;
}

public static class Displays
{
    public static List<MonitorInfo> Enumerate()
    {
        var list = new List<MonitorInfo>();
        Native.EnumDisplayMonitors(0, 0, (nint h, nint _, ref RECT _, nint _) =>
        {
            var m = Native.MonitorOf(h);
            var dd = new DISPLAY_DEVICE { cb = System.Runtime.InteropServices.Marshal.SizeOf<DISPLAY_DEVICE>() };
            string? path = null;
            // EDD_GET_DEVICE_INTERFACE_NAME (1) on the monitor child device returns the stable interface path.
            if (Native.EnumDisplayDevices(m.device, 0, ref dd, 1)) path = dd.DeviceID;
            var id = MonitorIdentity.FromDevicePath(path, m.device);
            list.Add(new MonitorInfo(id, m.device, h, m.bounds, m.work, m.dpi, m.primary));
            return true;
        }, 0);
        // twin monitors without distinct ids: disambiguate by order
        foreach (var g in list.GroupBy(x => x.Id).Where(g => g.Count() > 1))
            foreach (var (m, i) in g.Select((m, i) => (m, i)).Skip(1)) list[list.IndexOf(m)] = m with { Id = $"{m.Id}~{i}" };
        return list.OrderByDescending(m => m.Primary).ThenBy(m => m.Bounds.Left).ToList();
    }
}

public static class CoexistenceProbe
{
    public static IReadOnlyList<DetectedTool> Run()
    {
        var procs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var mods = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            foreach (var p in Process.GetProcesses()) { procs.Add(p.ProcessName); p.Dispose(); }
            foreach (var e in Process.GetProcessesByName("explorer"))
            {
                try
                {
                    var proxy = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "dxgi.dll");
                    foreach (ProcessModule m in e.Modules) mods.Add(string.Equals(m.FileName, proxy, StringComparison.OrdinalIgnoreCase) ? "ExplorerPatcher (dxgi proxy)" : m.ModuleName);
                } catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) { }
                e.Dispose();
            }
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) { }
        var markers = new HashSet<string>();
        using (var k = Registry.CurrentUser.OpenSubKey(@"Software\ExplorerPatcher"))
            if (k?.GetValue("OldTaskbar") is int v && v != 0) markers.Add("ExplorerPatcher");
        return CoexistenceDetector.Detect(new(procs, mods, markers));
    }
}

/// <summary>Raises Changed (debounced) when Explorer\Advanced, Personalize or Search values change.</summary>
public sealed class RegistryWatcher : IDisposable
{
    readonly string[] _paths = [@"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", @"Software\Microsoft\Windows\CurrentVersion\Search"];
    readonly List<Thread> _threads = [];
    readonly ManualResetEvent _stop = new(false);
    readonly System.Windows.Threading.DispatcherTimer _debounce;
    public event Action? Changed;

    public RegistryWatcher()
    {
        _debounce = new(System.Windows.Threading.DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(400) };
        _debounce.Tick += (_, _) => { _debounce.Stop(); Changed?.Invoke(); };
        foreach (var p in _paths)
        {
            var t = new Thread(() => Watch(p)) { IsBackground = true, Name = "regwatch" };
            _threads.Add(t); t.Start();
        }
    }

    void Watch(string path)
    {
        using var key = Registry.CurrentUser.OpenSubKey(path);
        if (key is null) return;
        using var evt = new AutoResetEvent(false);
        var handle = key.Handle.DangerousGetHandle();
        while (true)
        {
            if (Native.RegNotifyChangeKeyValue(handle, false, 4 /*LAST_SET*/, evt.SafeWaitHandle.DangerousGetHandle(), true) != 0) return;
            if (WaitHandle.WaitAny([evt, _stop]) == 1) return;
            System.Windows.Application.Current?.Dispatcher.BeginInvoke(() => { _debounce.Stop(); _debounce.Start(); });
        }
    }

    public void Dispose() { _stop.Set(); foreach (var t in _threads) t.Join(500); _stop.Dispose(); }
}

/// <summary>Shows or hides the native taskbar window of each monitor.</summary>
public static class NativeBars
{
    public static void Show(IReadOnlySet<nint> hiddenMonitors)
    {
        foreach (var h in NativeTint.TrayWindows())
        {
            var hide = hiddenMonitors.Contains(Native.MonitorFromWindow(h, 2));
            if (hide == Native.IsWindowVisible(h)) Native.ShowWindow(h, hide ? 0 : 8 /*SW_SHOWNA*/);
        }
    }
}

/// <summary>Per-monitor dark tint on the native bars, re-applied by the coordinator on every relevant event.</summary>
public static class NativeTint
{
    public static IEnumerable<nint> TrayWindows()
    {
        var main = Native.FindWindow("Shell_TrayWnd", null);
        if (main != 0) yield return main;
        nint sec = 0;
        while ((sec = Native.FindWindowEx(0, sec, "Shell_SecondaryTrayWnd", null)) != 0) yield return sec;
    }

    public static void Apply(IEnumerable<MonitorInfo> monitors, AppSettings s)
    {
        foreach (var hwnd in TrayWindows())
        {
            var hmon = Native.MonitorFromWindow(hwnd, 2);
            var mon = monitors.FirstOrDefault(m => m.Handle == hmon);
            if (mon is null) continue;
            var f = s.Monitors.TryGetValue(mon.Id, out var p) ? p.Features : null;
            var on = f is not null && f.TryGetValue("native-tint", out var st) && st is { Managed: true, Value: 1 };
            if (!on) continue;
            var argb = f!.TryGetValue("native-tint-colour", out var c) && c.Value is int v ? (uint)v : (uint)FeatureTable.Get("native-tint-colour").WindowsDefault;
            // GradientColor is ABGR
            var abgr = (argb & 0xFF000000) | ((argb & 0xFF) << 16) | (argb & 0xFF00) | ((argb >> 16) & 0xFF);
            Native.SetTint(hwnd, 2, abgr);
        }
    }

    public static void Clear() { foreach (var h in TrayWindows()) Native.SetTint(h, 0, 0); }
}
