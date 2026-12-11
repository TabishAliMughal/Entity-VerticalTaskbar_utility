using System.Text.Json;

namespace EntityVerticalTaskbar.Core;

public sealed class FeatureState
{
    public bool Managed { get; set; }
    public int? Value { get; set; }
    public int? SavedOriginal { get; set; }
    public bool HasSavedOriginal { get; set; }
}

public sealed class MonitorProfile
{
    public string Name { get; set; } = "";
    public Dictionary<string, FeatureState> Features { get; set; } = new();
    public List<string> Pinned { get; set; } = new();
}

public sealed class AppSettings
{
    public const int CurrentVersion = 1;
    public int Version { get; set; } = CurrentVersion;
    public bool CustomEverywhere { get; set; }
    public bool Autostart { get; set; }
    public bool RestoreOnExit { get; set; } = true;
    public bool FirstRunDone { get; set; }
    public bool? NativePositionSupported { get; set; }
    public Dictionary<string, FeatureState> Features { get; set; } = new();
    public Dictionary<string, MonitorProfile> Monitors { get; set; } = new();

    public FeatureState State(string id) => Features.TryGetValue(id, out var s) ? s : Features[id] = new();
    public MonitorProfile Profile(string monitorId) => Monitors.TryGetValue(monitorId, out var p) ? p : Monitors[monitorId] = new();
}

public sealed class SettingsStore(string path)
{
    static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
    public string Path { get; } = path;

    public AppSettings Load()
    {
        if (!File.Exists(Path)) return new();
        try
        {
            var s = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(Path)) ?? throw new JsonException();
            return Migrate(s);
        }
        catch (Exception e) when (e is JsonException or IOException or NotSupportedException)
        {
            File.Copy(Path, Path + ".corrupt", true);
            return new();
        }
    }

    static AppSettings Migrate(AppSettings s)
    {
        // v1 is the first schema; later versions add steps here.
        if (s.Version > AppSettings.CurrentVersion) return s;
        s.Version = AppSettings.CurrentVersion;
        return s;
    }

    public void Save(AppSettings s)
    {
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!);
        var tmp = Path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(s, Json));
        if (File.Exists(Path)) File.Replace(tmp, Path, null); else File.Move(tmp, Path);
    }
}
