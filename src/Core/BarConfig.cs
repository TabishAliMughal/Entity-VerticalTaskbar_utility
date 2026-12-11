namespace EntityVerticalTaskbar.Core;

public sealed record BarConfig(
    Edge Edge, int Thickness, int Alignment, bool SmallIcons, int IconSize, int Spacing, bool Labels, bool AutoHide,
    int Backdrop, uint Colour, int Opacity, uint MaxColour, bool UseMaxColour, int Corner, int Margin, bool AllWindows,
    bool Start, bool Clock, bool ShowDesktop, bool Scroll, bool MiddleClose, bool HideFullscreen, bool MoveButtons,
    bool Thumbnails, bool PinnedOn, string Pinned, bool Hotkeys, DoubleClickAction DoubleClick, bool IconAnim)
{
    /// <summary>Builds the bar config from a monitor profile; unmanaged or missing values fall back to defaults.</summary>
    public static BarConfig From(MonitorProfile? p, Edge? edgeOverride = null)
    {
        int V(string id)
        {
            var d = FeatureTable.Get(id);
            return p is not null && p.Features.TryGetValue(id, out var s) && s is { Managed: true, Value: int v } ? v : d.WindowsDefault;
        }
        bool Bo(string id) => V(id) != 0;
        var icon = Bo("bar.smallIcons") ? Math.Min(V("bar.iconSize"), 16) : V("bar.iconSize");
        return new((Edge)(edgeOverride is { } e ? (int)e : V("bar.edge")), V("bar.thickness"), V("bar.alignment"), Bo("bar.smallIcons"), icon,
            V("bar.spacing"), Bo("bar.labels"), Bo("bar.autoHide"), V("bar.backdrop"), (uint)V("bar.colour"), V("bar.opacity"),
            (uint)V("bar.maxColour"), Bo("bar.useMaxColour"), V("bar.corner"), V("bar.margin"), Bo("bar.allWindows"),
            Bo("bar.start"), Bo("bar.clock"), Bo("bar.showDesktop"), Bo("bar.scroll"), Bo("bar.middleClose"), Bo("bar.hideFullscreen"), Bo("bar.moveButtons"),
            Bo("bar.thumbnails"), Bo("bar.pinned"), p is null ? "" : string.Join("|", p.Pinned), Bo("bar.hotkeys"), (DoubleClickAction)V("bar.dblClick"), Bo("bar.iconAnim"));
    }

    public IReadOnlyList<string> PinnedPaths => PinnedOn ? Pinned.Split('|', StringSplitOptions.RemoveEmptyEntries) : [];

    public bool Vertical => Edge is Edge.Left or Edge.Right;
}
