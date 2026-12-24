namespace EntityVerticalTaskbar.Core;

public interface IRegistryStore
{
    int? GetDword(string path, string name);
    void SetDword(string path, string name, int value);
    void Delete(string path, string name);
}

public interface IThemeBroadcaster { void Broadcast(); }

public static class Refusal
{
    /// <summary>Runs a settings write; false when Windows refuses it (e.g. the UCPD driver protects TaskbarDa).</summary>
    public static bool Try(Action write)
    {
        try { write(); return true; }
        catch (Exception e) when (e is UnauthorizedAccessException or System.Security.SecurityException or IOException) { return false; }
    }
}

/// <summary>Reads, applies and restores native registry features. Never writes unless the feature is managed and available.</summary>
public sealed class FeatureEngine(IRegistryStore reg, AppSettings settings, IThemeBroadcaster? broadcaster = null)
{
    public ISet<string> BlockedFeatures { get; set; } = new HashSet<string>();
    readonly HashSet<string> _failed = [];

    /// <summary>Raised once per feature when Windows does not accept a change.</summary>
    public event Action<FeatureDef>? Refused;

    public int? Read(FeatureDef f) => f.Path is null ? null : reg.GetDword(f.Path, f.Name!);

    /// <summary>Values the app has borrowed to make room for its own bar: feature id to the value to give back.</summary>
    public IDictionary<string, int?> Lent { get; set; } = new Dictionary<string, int?>();

    public void Borrow(FeatureDef f, int value, Action save)
    {
        if (BlockedFeatures.Contains(f.Id)) return;
        var cur = Read(f);
        if (!Lent.ContainsKey(f.Id))
        {
            if (cur == value) return;
            Lent[f.Id] = cur; save();
        }
        if (cur != value && !Refusal.Try(() => reg.SetDword(f.Path!, f.Name!, value))) Refuse(f);
    }

    /// <summary>Gives a borrowed value back; a choice the user made meanwhile wins over the old value.</summary>
    public void Return(FeatureDef f, Action save)
    {
        if (!Lent.TryGetValue(f.Id, out var original)) return;
        var chosen = Chosen(f) ?? original;
        Lent.Remove(f.Id);
        Write(f, chosen);
        save();
    }

    int? Chosen(FeatureDef f) => settings.Features.TryGetValue(f.Id, out var st) && st is { Managed: true } ? st.Value : null;

    public FeatureStatus Status(FeatureDef f)
    {
        if (BlockedFeatures.Contains(f.Id)) return FeatureStatus.Blocked;
        if (f.Mechanism != Mechanism.Registry) return FeatureStatus.Available;
        return _failed.Contains(f.Id) ? FeatureStatus.Unavailable : FeatureStatus.Available;
    }

    public int Effective(FeatureDef f) => (Lent.TryGetValue(f.Id, out var lent) ? Chosen(f) ?? lent : Read(f)) ?? f.WindowsDefault;

    public bool Apply(FeatureDef f, int value)
    {
        if (f.Mechanism != Mechanism.Registry || Status(f) != FeatureStatus.Available) return false;
        value = Math.Clamp(value, f.Min, f.Choices is null ? f.Max : int.MaxValue);
        var st = settings.State(f.Id);
        var isLent = Lent.TryGetValue(f.Id, out var lent);
        if (!st.HasSavedOriginal) { st.SavedOriginal = isLent ? lent : Read(f); st.HasSavedOriginal = true; }
        st.Managed = true;
        st.Value = value;
        if (isLent) return true;
        if (!Refusal.Try(() => reg.SetDword(f.Path!, f.Name!, value)) || Read(f) != value)
        {
            // Forget the choice, or every later start would try the same write again.
            st.Managed = false; st.Value = null;
            if (Read(f) == st.SavedOriginal) { st.HasSavedOriginal = false; st.SavedOriginal = null; }
            Refuse(f);
            return false;
        }
        if (f.BroadcastTheme) broadcaster?.Broadcast();
        return true;
    }

    void Refuse(FeatureDef f) { if (_failed.Add(f.Id)) Refused?.Invoke(f); }

    void Write(FeatureDef f, int? value)
    {
        if (Lent.ContainsKey(f.Id)) { Lent[f.Id] = value; return; }
        if (Read(f) == value) return;
        if (!Refusal.Try(() => { if (value is int v) reg.SetDword(f.Path!, f.Name!, v); else reg.Delete(f.Path!, f.Name!); })) Refuse(f);
    }

    /// <summary>Puts back the value found before the first change (or removes it if it was absent).</summary>
    public void RestoreOriginal(FeatureDef f)
    {
        if (f.Path is null) return;
        var st = settings.State(f.Id);
        if (st.HasSavedOriginal) Write(f, st.SavedOriginal);
        st.Managed = false; st.Value = null; st.HasSavedOriginal = false; st.SavedOriginal = null;
        if (f.BroadcastTheme) broadcaster?.Broadcast();
    }

    public void RestoreWindowsDefault(FeatureDef f)
    {
        if (f.Path is null) return;
        Write(f, null);
        var st = settings.State(f.Id);
        st.Managed = false; st.Value = null;
        if (f.BroadcastTheme) broadcaster?.Broadcast();
    }

    public void RestoreGroup(string group, bool windowsDefault = false)
    {
        foreach (var f in FeatureTable.All.Where(x => x.Group == group && x.Mechanism == Mechanism.Registry))
            if (windowsDefault) RestoreWindowsDefault(f); else RestoreOriginal(f);
    }

    public void RestoreAll(bool windowsDefault = false)
    {
        foreach (var g in FeatureTable.All.Select(f => f.Group).Distinct()) RestoreGroup(g, windowsDefault);
    }

    /// <summary>Writes the saved originals back but keeps the user's choices, so the next start re-applies them.</summary>
    public void Suspend()
    {
        foreach (var f in FeatureTable.All.Where(x => x.Mechanism == Mechanism.Registry))
        {
            if (!settings.Features.TryGetValue(f.Id, out var st) || !st.Managed || !st.HasSavedOriginal) continue;
            Write(f, st.SavedOriginal);
        }
        broadcaster?.Broadcast();
    }

    /// <summary>Applies every managed feature (start-up).</summary>
    public void ApplyAllManaged()
    {
        foreach (var f in FeatureTable.All.Where(x => x.Mechanism == Mechanism.Registry))
            if (settings.Features.TryGetValue(f.Id, out var st) && st is { Managed: true, Value: int v }) Apply(f, v);
    }

    /// <summary>Re-applies managed features whose value was changed outside the app.</summary>
    public int ReapplyManaged()
    {
        var n = 0;
        foreach (var f in FeatureTable.All.Where(x => x.Mechanism == Mechanism.Registry))
            if (settings.Features.TryGetValue(f.Id, out var st) && st is { Managed: true, Value: int v } && Read(f) != v && Apply(f, v)) n++;
        return n;
    }
}
