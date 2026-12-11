namespace EntityVerticalTaskbar.Core;

public enum Edge { Left = 0, Top = 1, Right = 2, Bottom = 3 }
public enum BarKind { Native, Custom }

public sealed record MonitorWish(string Id, bool IsPrimary, Edge Edge, bool WantsCustom);
public sealed record MonitorPlan(string Id, BarKind Kind, Edge Edge, bool HideNative);
public sealed record Plan(Edge NativeEdge, bool NativeMultiDisplay, IReadOnlyList<MonitorPlan> Monitors);

/// <summary>Architecture section 3 as a pure function.</summary>
public static class Planner
{
    public static Plan Build(IReadOnlyList<MonitorWish> monitors, bool nativeSupported, bool customEverywhere)
    {
        var primary = monitors.FirstOrDefault(m => m.IsPrimary) ?? monitors[0];
        if (!nativeSupported || customEverywhere)
            return new(primary.Edge, false, monitors.Select(m => new MonitorPlan(m.Id, BarKind.Custom, m.Edge, m.IsPrimary)).ToList());

        var nativeEdge = primary.Edge;
        var anyDiffers = monitors.Any(m => m.WantsCustom || m.Edge != nativeEdge);
        var list = monitors.Select(m =>
        {
            if (m.IsPrimary) return new MonitorPlan(m.Id, BarKind.Native, nativeEdge, false);
            if (!anyDiffers) return new MonitorPlan(m.Id, BarKind.Native, nativeEdge, false);
            return new MonitorPlan(m.Id, BarKind.Custom, m.Edge, false);
        }).ToList();
        return new(nativeEdge, !anyDiffers && monitors.Count > 1, list);
    }
}

public static class MonitorIdentity
{
    /// <summary>Stable key from a display interface path such as \\?\DISPLAY#DELF007#4&amp;5bace4&amp;0&amp;UID4145#{guid}.</summary>
    public static string FromDevicePath(string? devicePath, string fallback)
    {
        if (string.IsNullOrWhiteSpace(devicePath)) return fallback;
        var parts = devicePath.Split('#');
        return parts.Length >= 3 && parts[1].Length > 0 ? $"{parts[1]}#{parts[2]}" : fallback;
    }
}

public sealed record WindowInfo(bool Visible, bool HasOwner, bool ToolWindow, bool AppWindow, bool Cloaked, bool HasTitle);

public static class WindowFilter
{
    public static bool IsTaskbarWindow(WindowInfo w) =>
        w.Visible && !w.Cloaked && w.HasTitle && (w.AppWindow || (!w.HasOwner && !w.ToolWindow));
}

public sealed record DetectedTool(string Name, string[] AffectedFeatures);

public sealed record CoexistenceSnapshot(IReadOnlySet<string> Processes, IReadOnlySet<string> Modules, IReadOnlySet<string> RegistryMarkers);

public static class CoexistenceDetector
{
    static readonly string[] TaskbarFeatures = ["position", "alignment", "size", "multi-display", "apps-on", "combine-main", "combine-other", "small-icons", "far-corner", "badges", "animations", "tablet-autohide"];

    public static IReadOnlyList<DetectedTool> Detect(CoexistenceSnapshot s)
    {
        var r = new List<DetectedTool>();
        bool Mod(string part) => s.Modules.Any(m => m.Contains(part, StringComparison.OrdinalIgnoreCase));
        bool Proc(string p) => s.Processes.Contains(p, StringComparer.OrdinalIgnoreCase);
        if (s.RegistryMarkers.Contains("ExplorerPatcher") || Mod("ep_taskbar") || Mod("ExplorerPatcher"))
            r.Add(new("ExplorerPatcher", TaskbarFeatures));
        if (Proc("StartAllBack") || Mod("StartAllBack") || Mod("StartIsBack")) r.Add(new("StartAllBack", TaskbarFeatures));
        if (Proc("windhawk") || Mod("windhawk")) r.Add(new("Windhawk", TaskbarFeatures));
        if (Proc("Start11Svc") || Proc("Start11") || Mod("Start11")) r.Add(new("Start11", ["start-layout", "start-recent-apps", "start-recent-docs", "start-recommend"]));
        return r;
    }
}
