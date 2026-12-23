namespace EntityVerticalTaskbar.Core;

public enum DoubleClickAction { None = 0, ShowDesktop = 1, TaskManager = 2, Start = 3 }

public sealed record RunningApp(long Id, string? ExePath);
public sealed record LayoutEntry(string? PinnedPath, long? WindowId);

public static class PinnedLayout
{
    /// <summary>Pinned apps first in pin order (one entry per open window, or one launcher if none), then unpinned windows in their own order.</summary>
    public static List<LayoutEntry> Merge(IReadOnlyList<string> pinned, IReadOnlyList<RunningApp> running)
    {
        var result = new List<LayoutEntry>();
        var used = new HashSet<long>();
        foreach (var pin in pinned.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var matches = running.Where(r => r.ExePath is not null && string.Equals(r.ExePath, pin, StringComparison.OrdinalIgnoreCase)).ToList();
            if (matches.Count == 0) result.Add(new(pin, null));
            foreach (var m in matches) { result.Add(new(pin, m.Id)); used.Add(m.Id); }
        }
        result.AddRange(running.Where(r => !used.Contains(r.Id)).Select(r => new LayoutEntry(null, r.Id)));
        return result;
    }
}

public static class Hotkeys
{
    /// <summary>Hotkey digit 1..9 to a zero-based button index, or null when there is no such button.</summary>
    public static int? IndexFor(int digit, int buttonCount) => digit is >= 1 and <= 9 && digit <= buttonCount ? digit - 1 : null;
}

public static class BarSize
{
    /// <summary>Bar thickness (DIPs, without the floating margin) when its inner edge is dragged to the pointer (physical pixels).</summary>
    public static int FromPointer(Edge edge, (int L, int T, int R, int B) bar, (int X, int Y) pointer, double scale, int margin)
    {
        var px = edge switch { Edge.Left => pointer.X - bar.L, Edge.Right => bar.R - pointer.X, Edge.Top => pointer.Y - bar.T, _ => bar.B - pointer.Y };
        var d = FeatureTable.Get("bar.thickness");
        return Math.Clamp((int)Math.Round(px / scale) - margin * 2, d.Min, d.Max);
    }
}

public static class ThumbnailMath
{
    public static (int W, int H) Fit(int srcW, int srcH, int maxW, int maxH)
    {
        if (srcW <= 0 || srcH <= 0) return (maxW, maxH);
        var k = Math.Min((double)maxW / srcW, (double)maxH / srcH);
        k = Math.Min(k, 1.0);
        return (Math.Max(1, (int)(srcW * k)), Math.Max(1, (int)(srcH * k)));
    }

    /// <summary>Top-left of a popup placed on the inner side of the bar, centred on the button and clamped to the monitor.</summary>
    public static (int X, int Y) Place(Edge edge, (int L, int T, int R, int B) button, (int W, int H) popup, (int L, int T, int R, int B) monitor, int gap = 8)
    {
        int x, y;
        switch (edge)
        {
            case Edge.Bottom: x = (button.L + button.R - popup.W) / 2; y = button.T - popup.H - gap; break;
            case Edge.Top: x = (button.L + button.R - popup.W) / 2; y = button.B + gap; break;
            case Edge.Left: x = button.R + gap; y = (button.T + button.B - popup.H) / 2; break;
            default: x = button.L - popup.W - gap; y = (button.T + button.B - popup.H) / 2; break;
        }
        return (Math.Clamp(x, monitor.L, Math.Max(monitor.L, monitor.R - popup.W)), Math.Clamp(y, monitor.T, Math.Max(monitor.T, monitor.B - popup.H)));
    }
}
