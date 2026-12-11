using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using EntityVerticalTaskbar.App.Interop;
using EntityVerticalTaskbar.Core;

namespace EntityVerticalTaskbar.App.Views;

/// <summary>Live DWM thumbnail of a window in a small non-activating popup beside the hovered button.</summary>
public sealed class ThumbnailPopup : Window
{
    const int MaxW = 280, MaxH = 180;
    nint _thumb;
    int _w, _h;
    public string? Status { get; private set; }
    public (int W, int H) SourceSize { get; private set; }

    public ThumbnailPopup()
    {
        WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false; Topmost = true; ShowActivated = false;
        Background = new SolidColorBrush(Color.FromRgb(32, 32, 32)); Width = 1; Height = 1;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var h = new WindowInteropHelper(this).Handle;
        Native.SetWindowLongPtr(h, Native.GWL_EXSTYLE, Native.GetWindowLongPtr(h, Native.GWL_EXSTYLE) | Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE);
    }

    /// <summary>Shows the popup for a source window; pixels are DWM-composited and never read by this process.</summary>
    public bool ShowFor(nint source, Edge edge, RECT button, RECT monitor)
    {
        Hide2();
        if (!IsLoaded && new WindowInteropHelper(this).EnsureHandle() == 0) return false;
        var dest = new WindowInteropHelper(this).Handle;
        var hr = NativeEx.DwmRegisterThumbnail(dest, source, out _thumb);
        if (hr != 0) { Status = $"register failed 0x{hr:X8}"; _thumb = 0; return false; }
        NativeEx.DwmQueryThumbnailSourceSize(_thumb, out var sz);
        SourceSize = (sz.cx, sz.cy);
        (_w, _h) = ThumbnailMath.Fit(sz.cx, sz.cy, MaxW, MaxH);
        var pad = 6;
        var (x, y) = ThumbnailMath.Place(edge, (button.Left, button.Top, button.Right, button.Bottom), (_w + 2 * pad, _h + 2 * pad), (monitor.Left, monitor.Top, monitor.Right, monitor.Bottom));
        Native.SetWindowPos(dest, -1, x, y, _w + 2 * pad, _h + 2 * pad, 0x10 | 0x40);
        var props = new NativeEx.DWM_THUMBNAIL_PROPERTIES { dwFlags = 0x1 | 0x4 | 0x8, rcDestination = new RECT { Left = pad, Top = pad, Right = pad + _w, Bottom = pad + _h }, opacity = 255, fVisible = 1 };
        NativeEx.DwmUpdateThumbnailProperties(_thumb, ref props);
        Status = "ok";
        return true;
    }

    public void Hide2()
    {
        if (_thumb != 0) { NativeEx.DwmUnregisterThumbnail(_thumb); _thumb = 0; }
        if (IsVisible) Hide();
    }

    protected override void OnClosed(EventArgs e) { Hide2(); base.OnClosed(e); }
}
