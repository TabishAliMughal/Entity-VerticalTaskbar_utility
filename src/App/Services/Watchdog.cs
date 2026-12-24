using System.Text.Json;

namespace EntityVerticalTaskbar.App.Services;

/// <summary>Crash-safe marker. Dirty = a previous run did not exit cleanly, so saved native state must be restored.</summary>
public sealed class RunState
{
    public bool Dirty { get; set; }
    public bool NativeAutoHideChanged { get; set; }
    public bool NativeAutoHideOriginal { get; set; }
    public bool NativeHidden { get; set; }
    public Dictionary<string, int?> Lent { get; set; } = [];
    public bool SecondaryShownWhileOff { get; set; }

    public static RunState Load()
    {
        try { return File.Exists(Paths.State) ? JsonSerializer.Deserialize<RunState>(File.ReadAllText(Paths.State)) ?? new() : new(); }
        catch (Exception e) when (e is JsonException or IOException) { return new(); }
    }

    public void Save() => File.WriteAllText(Paths.State, JsonSerializer.Serialize(this));
}
