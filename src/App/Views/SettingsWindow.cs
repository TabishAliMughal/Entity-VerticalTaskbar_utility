using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using EntityVerticalTaskbar.App.Services;
using EntityVerticalTaskbar.Core;
using Microsoft.Win32;

namespace EntityVerticalTaskbar.App.Views;

public sealed class SettingsWindow : Window
{
    readonly Coordinator _c;
    readonly ListBox _nav = new() { Width = 210 };
    readonly TextBox _search = new() { Margin = new Thickness(0, 0, 0, 6) };
    readonly StackPanel _page = new();
    readonly TextBlock _warn = new() { Foreground = Brushes.OrangeRed, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) };
    List<MonitorInfo> _monitors = [];

    public SettingsWindow(Coordinator c)
    {
        _c = c;
        Title = "Entity Vertical Taskbar"; Width = 1000; Height = 700; MinWidth = 760;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        var dock = new DockPanel();
        DockPanel.SetDock(_nav, Dock.Left); dock.Children.Add(_nav);
        var right = new DockPanel { Margin = new Thickness(12) };
        DockPanel.SetDock(_search, Dock.Top); DockPanel.SetDock(_warn, Dock.Top);
        System.Windows.Automation.AutomationProperties.SetName(_search, "Search options");
        right.Children.Add(_search); right.Children.Add(_warn);
        right.Children.Add(new ScrollViewer { Content = _page, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        dock.Children.Add(right);
        Content = dock;
        _nav.SelectionChanged += (_, _) => Render();
        _search.TextChanged += (_, _) => Render();
        c.Updated += OnUpdated;
        Closed += (_, _) => c.Updated -= OnUpdated;
        BuildNav();
    }

    void OnUpdated() { if (IsLoaded && _monitors.Count != _c.Monitors.Count) BuildNav(); }

    void BuildNav()
    {
        _monitors = _c.Monitors.Count > 0 ? _c.Monitors : Displays.Enumerate();
        var sel = _nav.SelectedIndex;
        _nav.Items.Clear();
        _nav.Items.Add("General");
        _nav.Items.Add("Windows taskbar (all monitors)");
        _nav.Items.Add("System tray icons");
        _nav.Items.Add("Start menu");
        foreach (var m in _monitors) _nav.Items.Add($"Monitor: {m.Name.TrimStart('\\', '.')}{(m.Primary ? " (primary)" : "")}");
        foreach (var id in _c.Settings.Monitors.Keys.Where(k => _monitors.All(m => m.Id != k)))
            _nav.Items.Add($"Unplugged: {_c.Settings.Monitors[id].Name}");
        _nav.SelectedIndex = sel < 0 ? 0 : Math.Min(sel, _nav.Items.Count - 1);
    }

    void Changed() { _c.Save(); _c.Apply(); }

    void Render()
    {
        _page.Children.Clear();
        _warn.Text = _c.Tools.Count == 0 ? "" :
            "Detected: " + string.Join(", ", _c.Tools.Select(t => t.Name)) + ". These tools replace or override parts of the Windows taskbar, so the native options below are blocked. Custom bars still work. Entity never changes their settings.";
        var idx = _nav.SelectedIndex;
        if (idx < 0) return;
        switch (idx)
        {
            case 0: General(); break;
            case 1: Groups(null, FeatureTable.GBehaviour, FeatureTable.GTaskbarItems, FeatureTable.GColour); break;
            case 2: Tray(); break;
            case 3: Groups(null, FeatureTable.GStart); break;
            default:
                var i = idx - 4;
                if (i < _monitors.Count) MonitorPage(_monitors[i].Id, _monitors[i].Name);
                else _page.Children.Add(new TextBlock { Text = "This monitor is not connected. Its settings are kept and apply when it returns.", TextWrapping = TextWrapping.Wrap });
                break;
        }
    }

    bool Match(FeatureDef f) => string.IsNullOrWhiteSpace(_search.Text) || f.Title.Contains(_search.Text, StringComparison.OrdinalIgnoreCase) || f.Group.Contains(_search.Text, StringComparison.OrdinalIgnoreCase);

    void Header(string group, Action? restore)
    {
        var p = new DockPanel { Margin = new Thickness(0, 14, 0, 4) };
        if (restore is not null)
        {
            var b = new Button { Content = "Restore group", Padding = new Thickness(8, 2, 8, 2) };
            b.Click += (_, _) => { restore(); Changed(); Render(); };
            DockPanel.SetDock(b, Dock.Right); p.Children.Add(b);
        }
        p.Children.Add(new TextBlock { Text = group, FontSize = 16, FontWeight = FontWeights.SemiBold });
        _page.Children.Add(p);
    }

    void Groups(MonitorProfile? profile, params string[] groups)
    {
        foreach (var g in groups)
        {
            var feats = FeatureTable.All.Where(f => f.Group == g && f.Mechanism == Mechanism.Registry && Match(f)).ToList();
            if (feats.Count == 0) continue;
            Header(g, () => _c.Engine.RestoreGroup(g));
            foreach (var f in feats) _page.Children.Add(new FeatureRow(f, new GlobalSource(_c.Engine, _c.Settings, f, Changed)));
        }
    }

    void MonitorPage(string id, string name)
    {
        var profile = _c.Settings.Profile(id);
        _page.Children.Add(new TextBlock { Text = "Native taskbars share one position and alignment on every monitor. To give this monitor its own edge, alignment, size or colour, switch on the custom bar below.", TextWrapping = TextWrapping.Wrap });
        var ident = new Button { Content = "Identify this monitor", HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 6, 0, 0), Padding = new Thickness(8, 2, 8, 2) };
        ident.Click += (_, _) => Identify(id);
        _page.Children.Add(ident);
        foreach (var g in new[] { FeatureTable.GTint, FeatureTable.GCustom })
        {
            var feats = FeatureTable.All.Where(f => f.Group == g && Match(f)).ToList();
            if (feats.Count == 0) continue;
            Header(g, () => { foreach (var f in feats) profile.Features.Remove(f.Id); });
            foreach (var f in feats) _page.Children.Add(new FeatureRow(f, new MonitorSource(profile, f, () => { Changed(); if (f.Mechanism == Mechanism.NativeTint) { NativeTint.Clear(); NativeTint.Apply(_c.Monitors, _c.Settings); } })));
        }
        if (string.IsNullOrWhiteSpace(_search.Text) || "pinned launchers".Contains(_search.Text, StringComparison.OrdinalIgnoreCase)) PinnedEditor(profile);
    }

    void PinnedEditor(MonitorProfile profile)
    {
        Header("Pinned launchers (shown when 'Pinned launchers' is on)", () => profile.Pinned.Clear());
        foreach (var path in profile.Pinned.ToList())
        {
            var row = new DockPanel { Margin = new Thickness(8, 2, 8, 2) };
            var rm = new Button { Content = "Remove", Padding = new Thickness(6, 1, 6, 1) };
            System.Windows.Automation.AutomationProperties.SetName(rm, $"Unpin {Path.GetFileName(path)}");
            rm.Click += (_, _) => { profile.Pinned.Remove(path); Changed(); Render(); };
            DockPanel.SetDock(rm, Dock.Right); row.Children.Add(rm); row.Children.Add(new TextBlock { Text = path, VerticalAlignment = VerticalAlignment.Center });
            _page.Children.Add(row);
        }
        var add = new Button { Content = "Pin an app...", HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(8, 6, 0, 0), Padding = new Thickness(8, 2, 8, 2) };
        add.Click += (_, _) =>
        {
            var d = new OpenFileDialog { Filter = "Programs|*.exe|All files|*.*" };
            if (d.ShowDialog(this) != true) return;
            if (!profile.Pinned.Contains(d.FileName, StringComparer.OrdinalIgnoreCase)) profile.Pinned.Add(d.FileName);
            Changed(); Render();
        };
        _page.Children.Add(add);
    }

    void Identify(string id)
    {
        var m = _monitors.First(x => x.Id == id);
        var w = new Window { WindowStyle = WindowStyle.None, ShowInTaskbar = false, Topmost = true, Background = Brushes.Black, Content = new TextBlock { Text = m.Name.TrimStart('\\', '.'), FontSize = 48, Foreground = Brushes.White, Margin = new Thickness(30) }, SizeToContent = SizeToContent.WidthAndHeight, WindowStartupLocation = WindowStartupLocation.Manual };
        w.SourceInitialized += (_, _) => Interop.Native.SetWindowPos(new System.Windows.Interop.WindowInteropHelper(w).Handle, -1, m.Bounds.Left + 60, m.Bounds.Top + 60, 0, 0, 0x1);
        w.Show();
        var t = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        t.Tick += (_, _) => { t.Stop(); w.Close(); };
        t.Start();
    }

    void Tray()
    {
        Header("System tray icons", () => TrayIcons.RestoreAll(_c.Settings, false));
        var clock = FeatureTable.All.Where(f => f.Group == FeatureTable.GTray && Match(f)).ToList();
        foreach (var f in clock) _page.Children.Add(new FeatureRow(f, new GlobalSource(_c.Engine, _c.Settings, f, Changed)));
        foreach (var it in TrayIcons.List().Where(i => string.IsNullOrWhiteSpace(_search.Text) || i.Name.Contains(_search.Text, StringComparison.OrdinalIgnoreCase)))
        {
            var cb = new CheckBox { Content = $"Show {it.Name} in the taskbar tray", IsChecked = it.Promoted, Margin = new Thickness(8, 4, 8, 4) };
            System.Windows.Automation.AutomationProperties.SetName(cb, $"Show {it.Name} in tray");
            var key = it.Key;
            cb.Click += (_, _) =>
            {
                if (TrayIcons.Set(_c.Settings, key, cb.IsChecked == true)) _c.Save();
                else { cb.IsChecked = cb.IsChecked != true; Refused(); }
            };
            _page.Children.Add(cb);
        }
    }

    void Refused() => MessageBox.Show(this, "Windows refused this change, so it was not applied.", "Entity Vertical Taskbar", MessageBoxButton.OK, MessageBoxImage.Warning);

    void General()
    {
        Header("General", null);
        CheckBox Opt(string text, bool v, Action<bool> set)
        {
            var cb = new CheckBox { Content = text, IsChecked = v, Margin = new Thickness(0, 4, 0, 4) };
            cb.Click += (_, _) => { set(cb.IsChecked == true); Changed(); };
            _page.Children.Add(cb); return cb;
        }
        Opt("Start with Windows", _c.Settings.Autostart, v => { if (Refusal.Try(() => Autostart.Set(v))) _c.Settings.Autostart = v; else { Refused(); Render(); } });
        Opt("Use custom bars on every monitor (hide the native taskbar)", _c.Settings.CustomEverywhere, v => _c.Settings.CustomEverywhere = v);
        Opt("Put the Windows settings back when Entity exits", _c.Settings.RestoreOnExit, v => _c.Settings.RestoreOnExit = v);
        var nativeText = _c.NativeBlocked ? "Native taskbar position: blocked (see the warning above)" :
            _c.NativeSupported ? "Native taskbar position: supported" : "Native taskbar position: not confirmed. Custom bars are used until you run the test.";
        _page.Children.Add(new TextBlock { Text = nativeText, Margin = new Thickness(0, 8, 0, 4) });
        var probe = new Button { Content = "Test native taskbar position (briefly moves the taskbar, then puts it back)", HorizontalAlignment = HorizontalAlignment.Left, Padding = new Thickness(8, 2, 8, 2) };
        probe.Click += async (_, _) =>
        {
            if (MessageBox.Show(this, "The Windows taskbar will move to another edge for about two seconds and then return. Continue?", "Test native position", MessageBoxButton.OKCancel) != MessageBoxResult.OK) return;
            probe.IsEnabled = false;
            var ok = await _c.ProbeNativeAsync();
            MessageBox.Show(this, ok ? "Supported: the native taskbar position can be controlled." : "Not supported or blocked. Custom bars will be used.", "Result");
            probe.IsEnabled = true; Changed(); Render();
        };
        _page.Children.Add(probe);
        Header("Restore", null);
        Button Act(string text, Action a)
        {
            var b = new Button { Content = text, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 4, 0, 4), Padding = new Thickness(8, 2, 8, 2) };
            b.Click += (_, _) => { a(); Render(); }; _page.Children.Add(b); return b;
        }
        Act("Restore my original settings", () => _c.RestoreEverything(false));
        Act("Reset everything to Windows defaults", () =>
        {
            if (MessageBox.Show(this, "This removes every taskbar, tray and Start value this app manages, so Windows uses its defaults.", "Reset to Windows defaults", MessageBoxButton.OKCancel) == MessageBoxResult.OK) _c.RestoreEverything(true);
        });
        Act(_c.Paused ? "Resume Entity" : "Pause Entity (restore the native taskbar)", () => { if (_c.Paused) _c.Resume(); else _c.Pause(); });
        Act("Export profile...", () =>
        {
            var d = new SaveFileDialog { Filter = "JSON|*.json", FileName = "entity-taskbar-profile.json" };
            if (d.ShowDialog(this) == true) File.Copy(Paths.Settings, d.FileName, true);
        });
        Act("Import profile...", () =>
        {
            var d = new OpenFileDialog { Filter = "JSON|*.json" };
            if (d.ShowDialog(this) != true) return;
            var imported = new SettingsStore(d.FileName).Load();
            _c.Settings.Features = imported.Features; _c.Settings.Monitors = imported.Monitors;
            _c.Settings.CustomEverywhere = imported.CustomEverywhere;
            _c.Save(); _c.Engine.ApplyAllManaged(); _c.Apply();
        });
        Header("About", null);
        _page.Children.Add(new TextBlock { Text = $"Entity Vertical Taskbar {typeof(SettingsWindow).Assembly.GetName().Version} (MIT licence). Settings: {Paths.Settings}", TextWrapping = TextWrapping.Wrap });
        if (_c.Tools.Count > 0) foreach (var t in _c.Tools) _page.Children.Add(new TextBlock { Text = $"{t.Name} affects: {string.Join(", ", t.AffectedFeatures)}", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) });
    }
}

public static class Autostart
{
    const string Run = @"Software\Microsoft\Windows\CurrentVersion\Run";
    public static void Set(bool on)
    {
        using var k = Registry.CurrentUser.CreateSubKey(Run);
        if (on) k.SetValue("EntityVerticalTaskbar", $"\"{Environment.ProcessPath}\" --tray"); else k.DeleteValue("EntityVerticalTaskbar", false);
    }
}
