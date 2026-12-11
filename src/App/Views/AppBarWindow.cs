using System.Windows.Automation;
using System.Collections.Specialized;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using EntityVerticalTaskbar.App.Interop;
using EntityVerticalTaskbar.App.Services;
using EntityVerticalTaskbar.Core;

namespace EntityVerticalTaskbar.App.Views;

/// <summary>A custom taskbar: an appbar registered with SHAppBarMessage on one monitor edge.</summary>
public sealed class AppBarWindow : Window
{
    readonly MonitorInfo _mon;
    readonly BarConfig _cfg;
    readonly WindowTracker _tracker;
    readonly IReadOnlyList<MonitorInfo> _all;
    readonly uint _callback = (uint)Native.RegisterWindowMessage("EntityVT.AppBar");
    readonly Panel _buttons;
    readonly Border _root = new();
    readonly TextBlock _clock = new() { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, Foreground = Brushes.White, TextAlignment = TextAlignment.Center };
    readonly DispatcherTimer _clockTimer = new() { Interval = TimeSpan.FromSeconds(20) };
    readonly DispatcherTimer _hideTimer = new() { Interval = TimeSpan.FromMilliseconds(150) };
    HwndSource? _src;
    bool _registered, _autoHide, _hidden, _fullscreen;
    RECT _shown;

    public Edge Edge => _cfg.Edge;
    public RECT Reserved => _shown;

    public AppBarWindow(MonitorInfo mon, BarConfig cfg, WindowTracker tracker, IReadOnlyList<MonitorInfo> all)
    {
        _mon = mon; _cfg = cfg; _tracker = tracker; _all = all;
        WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false; Topmost = true;
        ShowActivated = false; Focusable = false;
        var solid = cfg.Backdrop is 0 or 1;
        AllowsTransparency = solid;
        Background = Brushes.Transparent;
        Title = "Entity Vertical Taskbar bar";
        AutomationProperties.SetName(this, $"Taskbar on {mon.Name}");

        _buttons = new StackPanel { Orientation = cfg.Vertical ? Orientation.Vertical : Orientation.Horizontal };
        Content = _root;
        BuildContent();
        _tracker.Windows.CollectionChanged += OnWindows;
        _tracker.Changed += Rebuild;
        Loaded += (_, _) => { Rebuild(); };
    }

    void BuildContent()
    {
        var vertical = _cfg.Vertical;
        _root.Background = Fill(false);
        _root.CornerRadius = new CornerRadius(_cfg.Corner);
        _root.Margin = new Thickness(_cfg.Margin);
        var dock = new DockPanel { LastChildFill = true };
        var start = new Button { Content = "\u229E", FontSize = 18, Width = 40, Height = 40, Margin = new Thickness(2), Foreground = Brushes.White, Background = Brushes.Transparent, BorderThickness = new Thickness(0), ToolTip = "Start", Focusable = false };
        AutomationProperties.SetName(start, "Start");
        start.Click += (_, _) => Key(0x5B);
        var end = new StackPanel { Orientation = vertical ? Orientation.Vertical : Orientation.Horizontal };
        DockPanel.SetDock(end, vertical ? Dock.Bottom : Dock.Right);
        if (_cfg.ShowDesktop)
        {
            var sd = new Button { Content = "\u25AD", Width = 28, Height = 28, Foreground = Brushes.White, Background = Brushes.Transparent, BorderThickness = new Thickness(0), ToolTip = "Show desktop", Focusable = false };
            AutomationProperties.SetName(sd, "Show desktop");
            sd.Click += (_, _) => { Key(0x5B, 0x44); };
            end.Children.Add(sd);
        }
        if (_cfg.Clock)
        {
            _clock.Margin = new Thickness(6, 2, 6, 2);
            var cb = new Button { Content = _clock, Background = Brushes.Transparent, BorderThickness = new Thickness(0), Focusable = false, ToolTip = "Calendar" };
            AutomationProperties.SetName(cb, "Clock");
            cb.Click += (_, _) => Key(0x5B, 0x44 /*D*/, 0xA4);
            end.Children.Add(cb);
            UpdateClock(); _clockTimer.Tick += (_, _) => UpdateClock(); _clockTimer.Start();
        }
        dock.Children.Add(end);
        FrameworkElement tasks = _buttons;
        var align = _cfg.Alignment;
        if (align == 1)
        {
            var group = new StackPanel { Orientation = vertical ? Orientation.Vertical : Orientation.Horizontal };
            if (_cfg.Start) group.Children.Add(start);
            group.Children.Add(_buttons);
            Center(group, vertical); dock.Children.Add(group);
        }
        else
        {
            if (_cfg.Start) { DockPanel.SetDock(start, vertical ? Dock.Top : Dock.Left); dock.Children.Add(start); }
            if (align == 2) Center(tasks, vertical); else tasks.VerticalAlignment = VerticalAlignment.Top;
            dock.Children.Add(tasks);
        }
        _root.Child = dock;
        MouseWheel += (_, e) => { if (_cfg.Scroll) CycleWindows(e.Delta < 0 ? 1 : -1); };
    }

    static void Center(FrameworkElement e, bool vertical)
    {
        if (vertical) e.VerticalAlignment = VerticalAlignment.Center; else e.HorizontalAlignment = HorizontalAlignment.Center;
    }

    Brush Fill(bool maximised)
    {
        if (_cfg.Backdrop is 2 or 3) return Brushes.Transparent;
        var argb = maximised && _cfg.UseMaxColour ? _cfg.MaxColour : _cfg.Colour;
        var a = _cfg.Backdrop == 1 ? (byte)(0x40 * _cfg.Opacity / 100) : (byte)(255 * _cfg.Opacity / 100);
        var c = Color.FromArgb(a, (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb);
        var b = new SolidColorBrush(c); b.Freeze(); return b;
    }

    void UpdateClock() => _clock.Text = _cfg.Vertical ? DateTime.Now.ToString("HH\nmm") : DateTime.Now.ToString("t") + "\n" + DateTime.Now.ToString("d");

    IEnumerable<TrackedWindow> Mine => _tracker.Windows.Where(w => _cfg.AllWindows || w.Monitor == _mon.Handle);

    void OnWindows(object? s, NotifyCollectionChangedEventArgs e) { }

    void Rebuild()
    {
        var mine = Mine.ToList();
        _buttons.Children.Clear();
        foreach (var w in mine) _buttons.Children.Add(MakeButton(w));
        _root.Background = Fill(_tracker.Windows.Any(w => w.Monitor == _mon.Handle && !w.Minimized && Native.IsZoomed(w.Hwnd)));
    }

    UIElement MakeButton(TrackedWindow w)
    {
        var sz = _cfg.IconSize;
        var content = new StackPanel { Orientation = Orientation.Horizontal };
        content.Children.Add(new Image { Source = w.Icon, Width = sz, Height = sz });
        if (_cfg.Labels && !_cfg.Vertical) content.Children.Add(new TextBlock { Text = w.Title, MaxWidth = 140, TextTrimming = TextTrimming.CharacterEllipsis, Foreground = Brushes.White, Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
        var b = new Button
        {
            Content = content, ToolTip = w.Title, Focusable = false, Margin = new Thickness(_cfg.Spacing / 2.0), Padding = new Thickness(6),
            Background = w.Flashing ? Brushes.DarkOrange : w.Active ? new SolidColorBrush(Color.FromArgb(70, 255, 255, 255)) : Brushes.Transparent,
            BorderThickness = new Thickness(0, 0, 0, w.Minimized ? 0 : 2), BorderBrush = Brushes.DeepSkyBlue,
        };
        AutomationProperties.SetName(b, w.Title);
        b.Click += (_, _) => WindowTracker.Activate(w);
        b.MouseDown += (_, e) => { if (e.ChangedButton == MouseButton.Middle && _cfg.MiddleClose) WindowTracker.Close(w); };
        var menu = new ContextMenu();
        var restore = new MenuItem { Header = "Restore / activate" }; restore.Click += (_, _) => WindowTracker.Activate(w);
        var close = new MenuItem { Header = "Close window" }; close.Click += (_, _) => WindowTracker.Close(w);
        menu.Items.Add(restore); menu.Items.Add(close);
        if (_cfg.MoveButtons)
            foreach (var m in _all.Where(m => m.Handle != _mon.Handle))
            {
                var mv = new MenuItem { Header = $"Move to {m.Name.TrimStart('\\', '.')}" };
                mv.Click += (_, _) => MoveTo(w, m);
                menu.Items.Add(mv);
            }
        b.ContextMenu = menu;
        return b;
    }

    static void MoveTo(TrackedWindow w, MonitorInfo m)
    {
        if (Native.IsZoomed(w.Hwnd)) Native.ShowWindow(w.Hwnd, 9);
        Native.GetWindowRect(w.Hwnd, out var r);
        Native.SetWindowPos(w.Hwnd, 0, m.Work.Left + 40, m.Work.Top + 40, Math.Min(r.Width, m.Work.Width - 80), Math.Min(r.Height, m.Work.Height - 80), 0x14);
    }

    void CycleWindows(int dir)
    {
        var l = Mine.ToList(); if (l.Count == 0) return;
        var i = l.FindIndex(w => w.Active);
        WindowTracker.Activate(l[((i < 0 ? 0 : i) + dir + l.Count) % l.Count]);
    }

    static void Key(params byte[] keys)
    {
        foreach (var k in keys) Native.keybd_event(k, 0, 0, 0);
        foreach (var k in keys.Reverse()) Native.keybd_event(k, 0, 2, 0);
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        _src = (HwndSource)PresentationSource.FromVisual(this)!;
        var h = _src.Handle;
        var ex = Native.GetWindowLongPtr(h, Native.GWL_EXSTYLE);
        Native.SetWindowLongPtr(h, Native.GWL_EXSTYLE, ex | Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE);
        _src.AddHook(Hook);
        ApplyBackdrop(h);
        Register(h);
    }

    void ApplyBackdrop(nint h)
    {
        if (_cfg.Backdrop is not (2 or 3)) return;
        _src!.CompositionTarget.BackgroundColor = Colors.Transparent;
        var m = new NativeEx.MARGINS { L = -1, R = -1, T = -1, B = -1 };
        NativeEx.DwmExtendFrameIntoClientArea(h, ref m);
        var build = Environment.OSVersion.Version.Build;
        if (_cfg.Backdrop == 2 && build >= 22621) { var v = 2; Native.DwmSetWindowAttribute(h, Native.DWMWA_SYSTEMBACKDROP_TYPE, ref v, 4); }
        else
        {
            var argb = _cfg.Colour; var a = (uint)(0xCC * _cfg.Opacity / 100);
            Native.SetTint(h, 4, (a << 24) | ((argb & 0xFF) << 16) | (argb & 0xFF00) | ((argb >> 16) & 0xFF));
        }
        if (_cfg.Corner > 0) { var r = 2; Native.DwmSetWindowAttribute(h, Native.DWMWA_WINDOW_CORNER_PREFERENCE, ref r, 4); }
    }

    APPBARDATA Data(nint h) => new() { cbSize = Marshal.SizeOf<APPBARDATA>(), hWnd = h, uCallbackMessage = _callback, uEdge = (uint)_cfg.Edge };

    void Register(nint h)
    {
        var abd = Data(h);
        Native.SHAppBarMessage(Native.ABM_NEW, ref abd);
        _registered = true;
        if (_cfg.AutoHide)
        {
            abd.rc = _mon.Bounds; abd.lParam = 1;
            _autoHide = Native.SHAppBarMessage(Native.ABM_SETAUTOHIDEBAREX, ref abd) != 0;
            if (_autoHide) { _hideTimer.Tick += (_, _) => CheckHover(); _hideTimer.Start(); }
        }
        SetPos();
    }

    int Thickness => (int)Math.Round(_cfg.Thickness * _mon.Scale) + (int)Math.Round(_cfg.Margin * 2 * _mon.Scale);

    void SetPos()
    {
        if (_src is null) return;
        var h = _src.Handle;
        var abd = Data(h);
        abd.rc = _mon.Bounds;
        var t = Thickness;
        switch (_cfg.Edge)
        {
            case Edge.Left: abd.rc.Right = abd.rc.Left + t; break;
            case Edge.Right: abd.rc.Left = abd.rc.Right - t; break;
            case Edge.Top: abd.rc.Bottom = abd.rc.Top + t; break;
            default: abd.rc.Top = abd.rc.Bottom - t; break;
        }
        if (!_autoHide)
        {
            Native.SHAppBarMessage(Native.ABM_QUERYPOS, ref abd);
            switch (_cfg.Edge)
            {
                case Edge.Left: abd.rc.Right = abd.rc.Left + t; break;
                case Edge.Right: abd.rc.Left = abd.rc.Right - t; break;
                case Edge.Top: abd.rc.Bottom = abd.rc.Top + t; break;
                default: abd.rc.Top = abd.rc.Bottom - t; break;
            }
            Native.SHAppBarMessage(Native.ABM_SETPOS, ref abd);
        }
        _shown = abd.rc;
        Place(_hidden && _autoHide ? Collapsed(abd.rc) : abd.rc);
    }

    RECT Collapsed(RECT r)
    {
        const int strip = 2;
        switch (_cfg.Edge)
        {
            case Edge.Left: r.Right = r.Left + strip; break;
            case Edge.Right: r.Left = r.Right - strip; break;
            case Edge.Top: r.Bottom = r.Top + strip; break;
            default: r.Top = r.Bottom - strip; break;
        }
        return r;
    }

    void Place(RECT r) => Native.SetWindowPos(_src!.Handle, -1, r.Left, r.Top, r.Width, r.Height, 0x10);

    void CheckHover()
    {
        var p = System.Windows.Forms.Control.MousePosition;
        var inside = p.X >= _shown.Left && p.X < _shown.Right && p.Y >= _shown.Top && p.Y < _shown.Bottom;
        if (inside == !_hidden) return;
        _hidden = !inside; SetPos();
    }

    nint Hook(nint hwnd, int msg, nint w, nint l, ref bool handled)
    {
        if (msg == Native.WM_MOUSEACTIVATE) { handled = true; return 3; }
        if (msg == _callback)
        {
            if ((uint)w == Native.ABN_POSCHANGED) SetPos();
            else if ((uint)w == Native.ABN_FULLSCREENAPP && _cfg.HideFullscreen)
            {
                _fullscreen = l != 0;
                Native.SetWindowPos(hwnd, _fullscreen ? 1 : -1, 0, 0, 0, 0, 0x13);
                if (_fullscreen) Native.ShowWindow(hwnd, 0); else Native.ShowWindow(hwnd, 4);
            }
        }
        else if (msg == Native.WM_DPICHANGED || msg == Native.WM_DISPLAYCHANGE) SetPos();
        return 0;
    }

    public void Unregister()
    {
        _clockTimer.Stop(); _hideTimer.Stop();
        _tracker.Changed -= Rebuild;
        if (_registered && _src is not null)
        {
            var abd = Data(_src.Handle);
            if (_autoHide) { abd.rc = _mon.Bounds; abd.lParam = 0; Native.SHAppBarMessage(Native.ABM_SETAUTOHIDEBAREX, ref abd); abd = Data(_src.Handle); }
            Native.SHAppBarMessage(Native.ABM_REMOVE, ref abd);
            _registered = false;
        }
    }

    protected override void OnClosed(EventArgs e) { Unregister(); base.OnClosed(e); }
}
