using EntityVerticalTaskbar.Core;
using Xunit;

namespace EntityVerticalTaskbar.Tests;

sealed class FakeRegistry : IRegistryStore
{
    public Dictionary<(string, string), int> Values = new();
    public int? GetDword(string p, string n) => Values.TryGetValue((p, n), out var v) ? v : null;
    public void SetDword(string p, string n, int v) => Values[(p, n)] = v;
    public void Delete(string p, string n) => Values.Remove((p, n));
}

public class EngineTests
{
    static FeatureDef Pos => FeatureTable.Get("position");

    [Fact]
    public void ApplyThenRestoreOriginal_PutsBackValue()
    {
        var reg = new FakeRegistry(); reg.SetDword(Pos.Path!, Pos.Name!, 3);
        var e = new FeatureEngine(reg, new AppSettings());
        Assert.True(e.Apply(Pos, 0));
        Assert.Equal(0, reg.GetDword(Pos.Path!, Pos.Name!));
        e.RestoreOriginal(Pos);
        Assert.Equal(3, reg.GetDword(Pos.Path!, Pos.Name!));
    }

    [Fact]
    public void AbsentOriginal_IsRemovedOnRestore()
    {
        var reg = new FakeRegistry(); var e = new FeatureEngine(reg, new AppSettings());
        e.Apply(Pos, 1);
        e.RestoreOriginal(Pos);
        Assert.Null(reg.GetDword(Pos.Path!, Pos.Name!));
    }

    [Fact]
    public void OriginalSavedOnlyOnce()
    {
        var reg = new FakeRegistry(); reg.SetDword(Pos.Path!, Pos.Name!, 3);
        var e = new FeatureEngine(reg, new AppSettings());
        e.Apply(Pos, 0); e.Apply(Pos, 1);
        e.RestoreOriginal(Pos);
        Assert.Equal(3, reg.GetDword(Pos.Path!, Pos.Name!));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(null)]
    public void BorrowThenReturn_GivesBackExactValue(int? before)
    {
        var reg = new FakeRegistry(); if (before is int b) reg.SetDword(Pos.Path!, Pos.Name!, b);
        var e = new FeatureEngine(reg, new AppSettings());
        e.Borrow(Pos, 3, () => { }); e.Borrow(Pos, 3, () => { });
        Assert.Equal(3, reg.GetDword(Pos.Path!, Pos.Name!));
        Assert.Equal(before ?? 3, e.Effective(Pos));
        e.Return(Pos, () => { });
        Assert.Equal(before, reg.GetDword(Pos.Path!, Pos.Name!));
    }

    [Fact]
    public void ChoiceMadeWhileBorrowed_IsAppliedOnReturn()
    {
        var reg = new FakeRegistry(); reg.SetDword(Pos.Path!, Pos.Name!, 0);
        var e = new FeatureEngine(reg, new AppSettings());
        e.Borrow(Pos, 3, () => { });
        e.Apply(Pos, 2); e.ReapplyManaged();
        Assert.Equal(3, reg.GetDword(Pos.Path!, Pos.Name!));
        e.Return(Pos, () => { });
        Assert.Equal(2, reg.GetDword(Pos.Path!, Pos.Name!));
        e.RestoreOriginal(Pos);
        Assert.Equal(0, reg.GetDword(Pos.Path!, Pos.Name!));
    }

    [Fact]
    public void RestoreWhileBorrowed_ReturnsTrueOriginal()
    {
        var reg = new FakeRegistry(); reg.SetDword(Pos.Path!, Pos.Name!, 0);
        var e = new FeatureEngine(reg, new AppSettings());
        e.Apply(Pos, 2);
        e.Borrow(Pos, 3, () => { });
        e.RestoreAll();
        Assert.Equal(3, reg.GetDword(Pos.Path!, Pos.Name!));
        e.Return(Pos, () => { });
        Assert.Equal(0, reg.GetDword(Pos.Path!, Pos.Name!));
    }

    sealed class StuckRegistry : IRegistryStore
    {
        public int? GetDword(string p, string n) => null;
        public void SetDword(string p, string n, int v) { }
        public void Delete(string p, string n) { }
    }

    [Fact]
    public void WriteNotReflected_MarksUnavailableAndStopsWriting()
    {
        var e = new FeatureEngine(new StuckRegistry(), new AppSettings());
        var f = FeatureTable.Get("widgets");
        Assert.False(e.Apply(f, 0));
        Assert.Equal(FeatureStatus.Unavailable, e.Status(f));
    }

    // Stands in for the Windows UCPD driver, which denies writes to TaskbarDa.
    sealed class DenyingRegistry : IRegistryStore
    {
        public int? Current;
        public int? GetDword(string p, string n) => Current;
        public void SetDword(string p, string n, int v) => throw new UnauthorizedAccessException();
        public void Delete(string p, string n) => throw new UnauthorizedAccessException();
    }

    [Fact]
    public void RefusedWrite_DoesNotThrow_ReportsOnce_AndDropsTheSavedChoice()
    {
        var s = new AppSettings();
        var f = FeatureTable.Get("widgets");
        // What 26.12.23 left on disk after its crash.
        s.Features[f.Id] = new() { Managed = true, Value = 1, HasSavedOriginal = true };
        var e = new FeatureEngine(new DenyingRegistry(), s);
        var refused = 0;
        e.Refused += _ => refused++;
        e.ApplyAllManaged();
        Assert.False(e.Apply(f, 0));
        Assert.Equal(1, refused);
        Assert.False(s.Features[f.Id].Managed);
        Assert.False(s.Features[f.Id].HasSavedOriginal);
        Assert.Equal(FeatureStatus.Unavailable, e.Status(f));
    }

    [Fact]
    public void RefusedRestore_DoesNotThrow()
    {
        var s = new AppSettings();
        s.Features["widgets"] = new() { Managed = true, Value = 1, SavedOriginal = 1, HasSavedOriginal = true };
        var e = new FeatureEngine(new DenyingRegistry { Current = 0 }, s);
        e.Suspend();
        e.RestoreAll();
        e.RestoreAll(windowsDefault: true);
        Assert.False(s.Features["widgets"].Managed);
    }

    [Fact]
    public void AbsentUnverifiedValue_IsStillAvailable() =>
        Assert.Equal(FeatureStatus.Available, new FeatureEngine(new FakeRegistry(), new AppSettings()).Status(FeatureTable.Get("widgets")));

    [Fact]
    public void BlockedFeature_IsNeverWritten()
    {
        var reg = new FakeRegistry(); var e = new FeatureEngine(reg, new AppSettings()) { BlockedFeatures = new HashSet<string> { "position" } };
        Assert.Equal(FeatureStatus.Blocked, e.Status(Pos));
        Assert.False(e.Apply(Pos, 0));
        Assert.Empty(reg.Values);
    }

    [Fact]
    public void RestoreAll_ReturnsEveryManagedValue()
    {
        var reg = new FakeRegistry(); var s = new AppSettings(); var e = new FeatureEngine(reg, s);
        var before = new Dictionary<(string, string), int>();
        foreach (var f in FeatureTable.All.Where(x => x.Mechanism == Mechanism.Registry && x.Verified))
        { reg.SetDword(f.Path!, f.Name!, f.WindowsDefault); before[(f.Path!, f.Name!)] = f.WindowsDefault; }
        foreach (var f in FeatureTable.All.Where(x => x.Mechanism == Mechanism.Registry && x.Verified)) e.Apply(f, f.WindowsDefault == 0 ? 1 : 0);
        e.RestoreAll();
        Assert.Equal(before, reg.Values);
    }

    [Fact]
    public void ReapplyManaged_FixesExternalChange()
    {
        var reg = new FakeRegistry(); var e = new FeatureEngine(reg, new AppSettings());
        e.Apply(Pos, 0); reg.SetDword(Pos.Path!, Pos.Name!, 3);
        Assert.Equal(1, e.ReapplyManaged());
        Assert.Equal(0, reg.GetDword(Pos.Path!, Pos.Name!));
    }

    [Fact]
    public void FeatureIds_AreUnique() =>
        Assert.Equal(FeatureTable.All.Count, FeatureTable.All.Select(f => f.Id).Distinct().Count());
}

public class SettingsTests
{
    static string Tmp() => Path.Combine(Environment.GetEnvironmentVariable("EVT_TMP") ?? Path.GetTempPath(), "evt-" + Guid.NewGuid().ToString("N"), "settings.json");

    [Fact]
    public void SaveLoad_RoundTrips()
    {
        var p = Tmp(); var store = new SettingsStore(p);
        var s = new AppSettings(); s.State("position").Managed = true; s.Profile("DEL#1").Features["bar.edge"] = new() { Value = 1 };
        store.Save(s);
        var l = store.Load();
        Assert.True(l.Features["position"].Managed);
        Assert.Equal(1, l.Monitors["DEL#1"].Features["bar.edge"].Value);
        Directory.Delete(Path.GetDirectoryName(p)!, true);
    }

    [Fact]
    public void MissingFile_GivesDefaults() => Assert.Equal(AppSettings.CurrentVersion, new SettingsStore(Tmp()).Load().Version);

    [Fact]
    public void CorruptFile_RecoversAndKeepsBackup()
    {
        var p = Tmp(); Directory.CreateDirectory(Path.GetDirectoryName(p)!); File.WriteAllText(p, "{not json");
        var l = new SettingsStore(p).Load();
        Assert.Empty(l.Features);
        Assert.True(File.Exists(p + ".corrupt"));
        Directory.Delete(Path.GetDirectoryName(p)!, true);
    }

    [Fact]
    public void OldVersion_IsMigratedToCurrent()
    {
        var p = Tmp(); Directory.CreateDirectory(Path.GetDirectoryName(p)!); File.WriteAllText(p, "{\"Version\":0,\"Autostart\":true}");
        var l = new SettingsStore(p).Load();
        Assert.Equal(AppSettings.CurrentVersion, l.Version); Assert.True(l.Autostart);
        Directory.Delete(Path.GetDirectoryName(p)!, true);
    }
}

public class PlannerTests
{
    static MonitorWish M(string id, bool p, Edge e, bool c = false) => new(id, p, e, c);

    [Fact]
    public void SameEdge_AllNativeWithMultiDisplay()
    {
        var plan = Planner.Build([M("a", true, Edge.Left), M("b", false, Edge.Left)], true, false);
        Assert.All(plan.Monitors, m => Assert.Equal(BarKind.Native, m.Kind));
        Assert.True(plan.NativeMultiDisplay);
    }

    [Fact]
    public void DifferentEdge_SecondaryGetsCustomAndNativeMultiOff()
    {
        var plan = Planner.Build([M("a", true, Edge.Left), M("b", false, Edge.Bottom)], true, false);
        Assert.Equal(BarKind.Native, plan.Monitors[0].Kind);
        Assert.Equal(BarKind.Custom, plan.Monitors[1].Kind);
        Assert.Equal(Edge.Bottom, plan.Monitors[1].Edge);
        Assert.False(plan.NativeMultiDisplay);
        Assert.Equal(Edge.Left, plan.NativeEdge);
    }

    [Fact]
    public void Unsupported_AllCustomAndNativeHidden()
    {
        var plan = Planner.Build([M("a", true, Edge.Left), M("b", false, Edge.Left)], false, false);
        Assert.All(plan.Monitors, m => Assert.Equal(BarKind.Custom, m.Kind));
        Assert.All(plan.Monitors, m => Assert.True(m.HideNative));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void NativeIsHiddenExactlyWhereACustomBarGoes(bool supported)
    {
        var plan = Planner.Build([M("a", true, Edge.Left, true), M("b", false, Edge.Bottom)], supported, false);
        Assert.All(plan.Monitors, m => Assert.Equal(BarKind.Custom, m.Kind));
        Assert.All(plan.Monitors, m => Assert.True(m.HideNative));
    }

    [Fact]
    public void PrimaryWantingCustom_GetsItEvenOnTheNativeEdge()
    {
        var m = Assert.Single(Planner.Build([M("a", true, Edge.Left, true)], true, false).Monitors);
        Assert.Equal((BarKind.Custom, true), (m.Kind, m.HideNative));
    }

    [Fact]
    public void CustomEverywhere_OverridesSupport() =>
        Assert.All(Planner.Build([M("a", true, Edge.Top)], true, true).Monitors, m => Assert.Equal(BarKind.Custom, m.Kind));

    [Fact]
    public void Undock_ProducesSinglePrimaryPlan()
    {
        var plan = Planner.Build([M("a", true, Edge.Left)], true, false);
        Assert.Single(plan.Monitors);
        Assert.False(plan.NativeMultiDisplay);
    }

    [Theory]
    [InlineData(@"\\?\DISPLAY#DELF007#4&5bace4&0&UID4145#{e6f07b5f}", "DELF007#4&5bace4&0&UID4145")]
    [InlineData(null, "fb")]
    [InlineData("garbage", "fb")]
    public void MonitorId(string? path, string expected) => Assert.Equal(expected, MonitorIdentity.FromDevicePath(path, "fb"));
}

public class FilterAndCoexistenceTests
{
    [Theory]
    [InlineData(true, false, false, false, false, true, true)]
    [InlineData(false, false, false, false, false, true, false)]
    [InlineData(true, false, false, false, true, true, false)]
    [InlineData(true, true, false, false, false, true, false)]
    [InlineData(true, true, false, true, false, true, true)]
    [InlineData(true, false, true, false, false, true, false)]
    [InlineData(true, false, false, false, false, false, false)]
    public void Filter(bool vis, bool owner, bool tool, bool app, bool cloaked, bool title, bool expected) =>
        Assert.Equal(expected, WindowFilter.IsTaskbarWindow(new(vis, owner, tool, app, cloaked, title)));

    static HashSet<string> S(params string[] v) => new(v);

    [Fact]
    public void ExplorerPatcher_DetectedAndNamesAffectedOptions()
    {
        var t = CoexistenceDetector.Detect(new(S(), S("ep_taskbar.5.dll"), S()));
        Assert.Equal("ExplorerPatcher", Assert.Single(t).Name);
        Assert.Contains("position", t[0].AffectedFeatures);
    }

    [Fact]
    public void ExplorerPatcher_LeftoverRegistryWithoutModules_NotDetected()
    {
        Assert.Empty(CoexistenceDetector.Detect(new(S(), S("dxgi.dll"), S("ExplorerPatcher"))));
        Assert.Single(CoexistenceDetector.Detect(new(S(), S(), S("ExplorerPatcher"))));
        Assert.Single(CoexistenceDetector.Detect(new(S(), S("ExplorerPatcher (dxgi proxy)"), S())));
    }

    [Fact]
    public void CleanSystem_NothingDetected() => Assert.Empty(CoexistenceDetector.Detect(new(S("explorer"), S("dxgi.dll"), S())));
}

public class BarConfigTests
{
    [Fact]
    public void Defaults_WhenNoProfile()
    {
        var c = BarConfig.From(null);
        Assert.Equal(Edge.Bottom, c.Edge); Assert.Equal(48, c.Thickness); Assert.True(c.Start);
    }

    [Fact]
    public void ManagedValuesWin_UnmanagedIgnored()
    {
        var p = new MonitorProfile();
        p.Features["bar.edge"] = new() { Managed = true, Value = 0 };
        p.Features["bar.thickness"] = new() { Managed = false, Value = 99 };
        var c = BarConfig.From(p);
        Assert.Equal(Edge.Left, c.Edge); Assert.True(c.Vertical); Assert.Equal(48, c.Thickness);
    }

    [Fact]
    public void SmallIcons_CapIconSize()
    {
        var p = new MonitorProfile(); p.Features["bar.smallIcons"] = new() { Managed = true, Value = 1 };
        Assert.Equal(16, BarConfig.From(p).IconSize);
    }
}

public class BarLogicTests
{
    [Theory]
    [InlineData(Edge.Left, 96, 500, 1.0, 0, 96)]
    [InlineData(Edge.Right, 1800, 500, 1.0, 0, 120)]
    [InlineData(Edge.Top, 500, 150, 1.5, 0, 100)]
    [InlineData(Edge.Bottom, 500, 1000, 1.0, 8, 64)]
    [InlineData(Edge.Left, 5, 500, 1.0, 0, 24)]
    [InlineData(Edge.Left, 900, 500, 1.0, 0, 160)]
    public void DragResize_ThicknessFromPointer(Edge edge, int x, int y, double scale, int margin, int expected) =>
        Assert.Equal(expected, BarSize.FromPointer(edge, (0, 0, 1920, 1080), (x, y), scale, margin));

    [Fact]
    public void Pinned_RunningReplacesLauncher_UnpinnedFollow()
    {
        var r = new[] { new RunningApp(1, @"C:\a\x.exe"), new RunningApp(2, @"C:\b\y.exe"), new RunningApp(3, @"c:\A\X.EXE") };
        var l = PinnedLayout.Merge([@"C:\a\x.exe", @"C:\z\z.exe"], r);
        Assert.Equal([(@"C:\a\x.exe", (long?)1), (@"C:\a\x.exe", 3), (@"C:\z\z.exe", null), (null, 2)], l.Select(e => (e.PinnedPath, e.WindowId)).ToArray());
    }

    [Fact]
    public void Pinned_DuplicatePinsCollapse() =>
        Assert.Single(PinnedLayout.Merge([@"C:\a.exe", @"c:\A.exe"], []));

    [Theory]
    [InlineData(1, 3, 0)] [InlineData(3, 3, 2)] [InlineData(4, 3, null)] [InlineData(0, 3, null)] [InlineData(10, 20, null)]
    public void Hotkey_Index(int digit, int count, int? expected) => Assert.Equal(expected, Hotkeys.IndexFor(digit, count));

    [Fact]
    public void Thumbnail_FitKeepsAspectAndNeverUpscales()
    {
        Assert.Equal((200, 100), ThumbnailMath.Fit(1920, 960, 200, 200));
        Assert.Equal((100, 50), ThumbnailMath.Fit(100, 50, 200, 200));
        Assert.Equal((200, 200), ThumbnailMath.Fit(0, 0, 200, 200));
    }

    [Fact]
    public void Popup_PlacedInsideBarAndClampedToMonitor()
    {
        var mon = (0, 0, 1920, 1080);
        Assert.Equal((0, 1080 - 48 - 100 - 8), ThumbnailMath.Place(Edge.Bottom, (0, 1032, 40, 1080), (200, 100), mon));
        Assert.Equal((48 + 8, 0), ThumbnailMath.Place(Edge.Left, (0, 0, 48, 40), (200, 100), mon));
        Assert.Equal((1920 - 200, 8 + 48), ThumbnailMath.Place(Edge.Top, (1900, 0, 1920, 48), (200, 100), mon));
    }

    [Fact]
    public void BarConfig_NewOptionsFromProfile()
    {
        var p = new MonitorProfile(); p.Pinned.AddRange([@"C:\a.exe", @"C:\b.exe"]);
        p.Features["bar.pinned"] = new() { Managed = true, Value = 1 };
        p.Features["bar.dblClick"] = new() { Managed = true, Value = 2 };
        var c = BarConfig.From(p);
        Assert.Equal(2, c.PinnedPaths.Count); Assert.Equal(DoubleClickAction.TaskManager, c.DoubleClick); Assert.False(c.Hotkeys);
        Assert.Empty(BarConfig.From(new MonitorProfile { Pinned = [@"C:\a.exe"] }).PinnedPaths);
    }
}
