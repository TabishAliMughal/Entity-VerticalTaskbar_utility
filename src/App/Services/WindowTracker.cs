using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using EntityVerticalTaskbar.App.Interop;
using EntityVerticalTaskbar.Core;

namespace EntityVerticalTaskbar.App.Services;

public sealed class TrackedWindow(nint hwnd) : INotifyPropertyChanged
{
    string _title = ""; ImageSource? _icon; bool _active, _flashing, _min; nint _monitor;
    public nint Hwnd { get; } = hwnd;
    public string? ExePath { get; set; }
    public string Title { get => _title; set => Set(ref _title, value, nameof(Title)); }
    public ImageSource? Icon { get => _icon; set => Set(ref _icon, value, nameof(Icon)); }
    public bool Active { get => _active; set => Set(ref _active, value, nameof(Active)); }
    public bool Flashing { get => _flashing; set => Set(ref _flashing, value, nameof(Flashing)); }
    public bool Minimized { get => _min; set => Set(ref _min, value, nameof(Minimized)); }
    public nint Monitor { get => _monitor; set => Set(ref _monitor, value, nameof(Monitor)); }
    public event PropertyChangedEventHandler? PropertyChanged;
    void Set<T>(ref T f, T v, string n) { if (!EqualityComparer<T>.Default.Equals(f, v)) { f = v; PropertyChanged?.Invoke(this, new(n)); } }
}

/// <summary>Window list from EnumWindows, kept current by the shell hook and out-of-context WinEvents (no injection).</summary>
public sealed class WindowTracker : IDisposable
{
    readonly HwndSource _src;
    readonly int _shellMsg = Native.RegisterWindowMessage("SHELLHOOK");
    readonly DispatcherTimer _throttle = new(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(60) };
    readonly List<nint> _hooks = [];
    readonly WinEventProc _proc;
    readonly HashSet<nint> _flashing = [];
    public ObservableCollection<TrackedWindow> Windows { get; } = [];
    public event Action? Changed;

    public WindowTracker()
    {
        _src = new HwndSource(new HwndSourceParameters("EntityVT.Tracker") { WindowStyle = unchecked((int)0x80000000), Width = 0, Height = 0 });
        _src.AddHook(Hook);
        Native.RegisterShellHookWindow(_src.Handle);
        _proc = (_, _, _, _, _, _, _) => Schedule();
        foreach (var (min, max) in new[] { (NativeEx.EVENT_SYSTEM_FOREGROUND, NativeEx.EVENT_SYSTEM_FOREGROUND), (NativeEx.EVENT_SYSTEM_MOVESIZEEND, NativeEx.EVENT_SYSTEM_MOVESIZEEND), (NativeEx.EVENT_SYSTEM_MINIMIZESTART, NativeEx.EVENT_SYSTEM_MINIMIZEEND) })
            _hooks.Add(NativeEx.SetWinEventHook(min, max, 0, _proc, 0, 0, 2));
        _throttle.Tick += (_, _) => { _throttle.Stop(); Refresh(); };
        Refresh();
    }

    void Schedule() { if (!_throttle.IsEnabled) _throttle.Start(); }

    nint Hook(nint hwnd, int msg, nint w, nint l, ref bool handled)
    {
        if (msg == _shellMsg)
        {
            var code = (int)w;
            if (code == Native.HSHELL_FLASH) { _flashing.Add(l); }
            else if (code == Native.HSHELL_WINDOWACTIVATED || code == Native.HSHELL_RUDEAPPACTIVATED) _flashing.Remove(l);
            Schedule();
        }
        return 0;
    }

    public static WindowInfo Describe(nint h)
    {
        var ex = (long)Native.GetWindowLongPtr(h, Native.GWL_EXSTYLE);
        Native.DwmGetWindowAttribute(h, Native.DWMWA_CLOAKED, out var cloaked, 4);
        var cls = Native.Class(h);
        return new(Native.IsWindowVisible(h), Native.GetWindow(h, 4) != 0, (ex & Native.WS_EX_TOOLWINDOW) != 0, (ex & Native.WS_EX_APPWINDOW) != 0, cloaked != 0 || cls == "Progman" || cls.StartsWith("Shell_", StringComparison.Ordinal), Native.Text(h).Length > 0);
    }

    public void Refresh()
    {
        var found = new List<nint>();
        Native.EnumWindows((h, _) => { if (h != _src.Handle && WindowFilter.IsTaskbarWindow(Describe(h))) found.Add(h); return true; }, 0);
        foreach (var gone in Windows.Where(w => !found.Contains(w.Hwnd)).ToList()) Windows.Remove(gone);
        var fg = Native.GetForegroundWindow();
        foreach (var h in found)
        {
            var tw = Windows.FirstOrDefault(w => w.Hwnd == h);
            if (tw is null) { tw = new TrackedWindow(h) { Icon = LoadIcon(h), ExePath = NativeEx.ExePathOf(h) }; Windows.Add(tw); }
            tw.Title = Native.Text(h);
            tw.Active = h == fg;
            tw.Minimized = Native.IsIconic(h);
            tw.Flashing = _flashing.Contains(h) && h != fg;
            tw.Monitor = Native.MonitorFromWindow(h, 2);
        }
        Changed?.Invoke();
    }

    static ImageSource? LoadIcon(nint h)
    {
        var ic = Native.SendMessage(h, Native.WM_GETICON, 2, 0);
        if (ic == 0) ic = Native.SendMessage(h, Native.WM_GETICON, 1, 0);
        if (ic == 0) ic = Native.GetClassLongPtr(h, -34);
        if (ic == 0) ic = Native.GetClassLongPtr(h, -14);
        if (ic == 0) return null;
        try
        {
            var bs = Imaging.CreateBitmapSourceFromHIcon(ic, System.Windows.Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            bs.Freeze(); return bs;
        }
        catch (Exception e) when (e is ArgumentException or System.Runtime.InteropServices.COMException) { return null; }
    }

    public static void Activate(TrackedWindow w)
    {
        if (w.Active && !w.Minimized) { Native.ShowWindow(w.Hwnd, 6); return; }
        if (Native.IsIconic(w.Hwnd)) Native.ShowWindow(w.Hwnd, 9);
        Native.SetForegroundWindow(w.Hwnd);
    }

    public static void Close(TrackedWindow w) => Native.PostMessage(w.Hwnd, Native.WM_CLOSE, 0, 0);

    public void Dispose()
    {
        _throttle.Stop();
        foreach (var h in _hooks) NativeEx.UnhookWinEvent(h);
        Native.DeregisterShellHookWindow(_src.Handle);
        _src.Dispose();
    }
}
