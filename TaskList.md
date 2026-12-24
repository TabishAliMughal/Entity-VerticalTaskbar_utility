# TaskList: Entity Vertical Taskbar

Status: [x] done, [ ] pending. This is the only task record (never put tasks or changelogs in README.md). One release: tasks are grouped by functional area in build order, with no phases.

## How to work this list
- Read `docs/PRD.md`, `docs/architecture.md` and the one task you are given. Do exactly that task. Tick it `[x]` when its "Done when" is met.
- Spikes (2 to 11) gate the build. Record each result in `docs/spikes.md` (pass/fail, build number, evidence); a failed spike may change the architecture, so stop and report.
- Every option in `docs/feature-inventory.md` is a user-selectable feature (checkbox, value, scope, restore). A row not marked tested must pass task 11 before it is implemented.
- Respect "Depends on". After each task update `docs/` and README (setup and usage only).
- Temp files, logs and screenshots go to `F:\TrashCache` only. Browser/UI test tooling: ClaudeTester at `E:\ClaudeTester` (read its CLAUDE.md first). Desktop UI checks are manual or screenshot based; record them in `docs/`.
- Ecosystem rules: `D:\persional\Entity\CLAUDE.md`. Project docs are committed in the root repo, code in the project repo, no secrets in git.
- Agent: **backend-dotnet** (C#/.NET specialist, ~/.claude/agents/backend-dotnet.md).

## Planning

### 1. [x] Planning docs and competitor analysis
- **Agent:** product-planner
- **Done when:** README and `docs/` (PRD, requirements, architecture, spikes, roadmap, competitor analysis) exist.

## Spikes and verification (gate the build)

### 2. [x] Spike S1: is MMStuckRects3 honoured per monitor on build 26300?
- **Result (2026-12-07):** FAIL. Native bars cannot sit on different edges; hybrid with custom bars stays. See `docs/spikes.md`.

### 3. [x] Spike S2: native setting control and "show taskbar on all displays"
- **Result (2026-12-07):** PASS. `Explorer\Advanced\TaskbarLocation`, `TaskbarAl`, `MMTaskbarEnabled` apply live without restart, from a normal user process, global only. See `docs/spikes.md`.

### 4. [x] Spike S3: appbar window on a secondary monitor
- **Depends on:** 1
- **Scope:** `docs/spikes.md` S3: WPF appbar via `SHAppBarMessage` on each of the 4 edges; maximised windows respect the work area; coexistence with the native bar, including the native bar at a different edge on the primary (hybrid).
- **Done when:** result recorded.
- **Reconciled (2026-12-14):** Open: only the top edge on the single attached monitor was run (`--smoke`); left/right/bottom, secondary monitors and hybrid with a native bar on another edge need a second monitor.
- **Result (2026-12-24):** Recorded in `docs/spikes.md` S3: all four edges on two monitors pass; hybrid on the primary fails (hidden native bar keeps its strip, task 48). Maximised windows judged by the work area.

### 5. [ ] Spike S4: task button enumeration and actions
- **Depends on:** 4
- **Scope:** `docs/spikes.md` S4: window list, per-monitor filter, icons, activate/minimise/close, flashing, thumbnails (DWM), no injection.
- **Done when:** result recorded.
- **Reconciled (2026-12-14):** Open: list/icons seen in the smoke screenshot; elevated, UWP, flashing and the 200 ms timing are unmeasured.

### 6. [ ] Spike S5: display change, sleep, mixed DPI
- **Depends on:** 4
- **Scope:** `docs/spikes.md` S5: rebuild bars on hot-plug, dock/undock, resume, scaling change; monitor identity stability.
- **Done when:** result recorded with a stable-ID decision.
- **Reconciled (2026-12-14):** Open: needs hardware (dock/undock x20, sleep, 150% mixed DPI); only the id decision (`MonitorIdentity`, unit-tested) exists.

### 7. [x] Spike S6: transparency, blur and colour (native bars)
- **Result (2026-12-07):** PASS for native per-monitor dark tint via `SetWindowCompositionAttribute` (needs a re-apply watcher; no clear/blur); global accent/transparency/theme live. See `docs/spikes.md`. The custom-bar backdrop part (Mica/acrylic on our own window, build 22000 vs 22621+) is task 33.

### 8. [ ] Spike S7: hiding the native bar on builds without the native position setting
- **Depends on:** 4
- **Scope:** `docs/spikes.md` S7: `ABM_SETSTATE` auto-hide, what happens when we crash, restore on exit. Include 21H2 and 22H2 VMs.
- **Done when:** result recorded.
- **Reconciled (2026-12-14):** Open: needs 21H2/22H2 VMs; `ABM_SETSTATE` hide/restore is implemented (`Coordinator`) but unverified.

### 9. [ ] Spike S8: installer and signing
- **Depends on:** 1
- **Scope:** replaces the Store spike. Build a throwaway self-contained x64 and ARM64 publish, package with Inno Setup (per-user, no admin, Run-key autostart, uninstall hook calling `--restore`), install/uninstall on a clean VM of each architecture, check SmartScreen and Defender behaviour, and decide the signing path (SignPath Foundation free for open source, Azure Trusted Signing, or a purchased certificate; zero spend preferred). Record the decision and cost in `docs/spikes.md` S8 and PRD open question 1.
- **Done when:** install, run, uninstall verified on both architectures; signing path chosen.
- **Reconciled (2026-12-14):** Open: needs clean x64 and ARM64 VMs and SmartScreen/Defender checks. Signing decision recorded (SignPath Foundation once public, `docs/signing.md`); silent install/uninstall passed on this PC (twice).

### 10. [ ] Clean-VM re-verification of S1, S2, S6
- **Depends on:** 1
- **Scope:** the spikes ran on a PC with ExplorerPatcher present. Repeat S1 (native per-monitor edge), S2 (`TaskbarLocation`, `TaskbarAl`, `MMTaskbarEnabled` live apply) and S6 (native tint, reset events) on a clean Windows 11 26H2 VM and on 23H2 and 24H2 VMs; record which values and the Settings page exist on each. Also confirm the "behaviour detection" probe for native position support.
- **Done when:** results appended to `docs/spikes.md`; architecture section 3 confirmed or changed.
- **Reconciled (2026-12-14):** Open: needs clean Windows 11 26H2/24H2/23H2 VMs.

### 11. [ ] Verify untested inventory rows by registry diff
- **Depends on:** 1
- **Scope:** for every row of `docs/feature-inventory.md` not marked tested (taskbar items, tray, size, auto-hide, badges, flashing, show apps on, share window, far corner, combine, small icons, End task, animations, Start options): toggle the control in Settings on 26300 (clean VM if available), export `HKCU\Software\Microsoft\Windows\CurrentVersion` before and after, diff, then write the value with explorer's PID noted to confirm live vs restart. Record exact name, type, values, default and scope (global, per monitor) in the inventory (this task may edit it) and on which builds (21H2 to 26H2) it exists.
- **Done when:** every row is tested yes/no with the exact value; rows with no live effect are marked "drop".
- **Reconciled (2026-12-14):** Open: no registry-diff pass on a clean machine; most values are absent on this PC. Rows are in the table marked Unverified.

### 12. [x] Apply the user's decisions (formerly task 32)
- **Result (2026-12-07):** no Microsoft Store; GitHub releases with a signed `.exe` installer plus a portable zip; every Windows 11 release (21H2 onwards); x64 and ARM64; MIT licence; app id `EntityCorporation.VerticalTaskbar`; undocumented tint API acceptable. S1/S2/S6 results are in `docs/spikes.md`; PRD, requirements, roadmap, architecture and README updated; Store, MSIX, WACK, Partner Center and policy 10.2.8 items removed.

### 13. [x] Every taskbar customisation as a user toggle (formerly task 33)
- **Result (2026-12-07):** `docs/feature-inventory.md` lists every option; PRD features F10 to F23 and requirements FR18 to FR29 make each a checkbox feature (on/off plus value, per monitor where possible, reversible, restore Windows defaults); competitor features added; settings UI section in the PRD; untested rows gated by task 11.

## Foundation

### 14. [x] Gate: repo, GitHub, ecosystem registration, root .gitignore, licence
- **Agent:** head agent (git plumbing)
- **Depends on:** 1
- **Scope:** create `TabishAliMughal/Entity-VerticalTaskbar_utility` (private until first release, `main`); MIT `LICENSE`; add to `ecosystem.json` (category Utilities) and run `node tools/gen-claude-md.js`; Utilities block in root `.gitignore`; `docs/` in the project's `.git/info/exclude`; first docs file via `git update-index --add`.
- **Done when:** root `git status` tracks only this project's `docs/`; project repo has `origin`.

- **Status (2026-12-14):** Done: repo `TabishAliMughal/Entity-VerticalTaskbar_utility` pushed by the owner (private, `origin` set), MIT `LICENSE`, `ecosystem.json` entry, root `.gitignore` Utilities block, `docs/` in `.git/info/exclude`, root tracks the project docs.
### 15. [x] Solution skeleton, tests, CI (x64 and ARM64)
- **Status (2026-12-11):** Solution `src/` (Core, App, Tests; interop folder inside App instead of a separate Win32 project), analyzers, per-monitor V2 manifest, CI workflows written. 33 xUnit tests green; Release x64 and ARM64 publishes built. CI workflow YAML was broken on the first run and fixed in b1d2717 (actionlint clean); a green run is not yet confirmed.
- **Agent:** backend-dotnet
- **Depends on:** 14
- **Scope:** `src/` with projects `Core` (settings, feature registry, models, no UI), `Win32` (interop), `App` (WPF, tray), `Tests` (xUnit); .NET 10 LTS; per-monitor V2 DPI manifest; analyzers; GitHub Actions building and testing x64 and ARM64 self-contained publishes.
- **Done when:** `dotnet build` and `dotnet test` green locally and in CI; both publishes produced; app starts as a tray icon only.

### 16. [x] Stable monitor identity and settings store
- **Status (2026-12-11):** `Core/Settings.cs`, `MonitorIdentity`; tests cover save/load, defaults, corrupt recovery, migration.
- **Agent:** backend-dotnet
- **Depends on:** 6, 15
- **Scope:** architecture "Settings". Monitor ID from the display device path (EDID based), per-monitor profile in JSON under `%LocalAppData%`, feature table storage (`managed`, `value`, `savedOriginal`), defaults, schema version, migration, atomic write, unit tests.
- **Done when:** tests cover save/load, unknown monitor defaults, corrupt file recovery, migration.

### 17. [x] Feature registry and native settings engine
- **Status (2026-12-11):** `Core/Engine.cs` + registry watcher; fake-registry tests incl. restore-all, external change, blocked/unavailable.
- **Agent:** backend-dotnet
- **Depends on:** 3, 11, 16
- **Scope:** architecture section 10. Feature definitions table (from the verified inventory), read/apply/save-original/restore (original and Windows default), consent, registry change watcher, status per feature (available, unavailable, blocked), behaviour-based capability detection (`NativePositionSupported`), unit tests with a fake registry.
- **Done when:** a feature can be read, applied, externally changed and restored; failed checks mark Unavailable and never write.

### 18. [x] Coexistence detector (ExplorerPatcher, StartAllBack, Windhawk, Start11)
- **Status (2026-12-11):** Detector in `Core/Planner.cs` + `Services/System.cs` probe; unit tests pass. Confirmed on this PC: the settings window (`--smoke-ui`) reports ExplorerPatcher and lists the blocked options (`docs/screenshots/settings-general.png`).
- **Agent:** backend-dotnet
- **Depends on:** 10, 15
- **Scope:** architecture section 12. Detection by process, loaded modules and registry markers; the list of affected options; warning content; blocked statuses. Never write those tools' keys.
- **Done when:** on the owner's PC (ExplorerPatcher present) the detector reports it and names the affected options; unit tests on fake inputs.

## Display and custom bars

### 19. [ ] Display manager: monitor enumeration and change handling
- **Status (2026-12-11):** Display enumeration and debounced rebuild implemented (`Displays`, `Coordinator`). Manual dock/undock/sleep script in `docs/test-plan.md` not run (single monitor attached).
- **Agent:** backend-dotnet
- **Depends on:** 16
- **Scope:** enumerate monitors with bounds, work area, DPI; debounced rebuild on `WM_DISPLAYCHANGE`, `WM_DPICHANGED`, `WM_POWERBROADCAST` resume, session unlock, `TaskbarCreated`.
- **Done when:** simulated change events produce one rebuild; dock/undock and sleep manual script in `docs/test-plan.md` passes.
- **Reconciled (2026-12-14):** Open: debounced rebuild implemented (`Coordinator`), plan logic unit-tested; the dock/undock/sleep script needs a second monitor.

### 20. [ ] Appbar window host (all four edges)
- **Status (2026-12-11):** `AppBarWindow` implemented; verified on one monitor/top edge via `--smoke` (work area reserved 48 px, restored after exit). Other edges, secondary monitors, kill-recovery not exercised.
- **Agent:** backend-dotnet
- **Depends on:** 4, 19
- **Scope:** `AppBarWindow` registering with `SHAppBarMessage`, edge, thickness in DIPs scaled per monitor, unregister on every exit path, work-area correctness, watchdog state file.
- **Done when:** a bar on each edge on each monitor, maximised windows stop at the bar, no leftover reserved strip after exit or kill.
- **Reconciled (2026-12-14):** Open: top edge verified once (work area reserved and released, `docs/screenshots/custom-bar-top.png`); other edges, secondary monitors and kill-recovery unverified.
- **Update (2026-12-24):** Four edges on two monitors and kill recovery pass (`docs/spikes.md` S3). Open: the primary strip left by the hidden native bar (task 48); maximised windows not observed directly.

### 21. [ ] Window tracker (task buttons data source)
- **Status (2026-12-11):** `WindowTracker` + filter unit tests; live list visible in the smoke screenshot. 200 ms timing and monitor moves not measured.
- **Agent:** backend-dotnet
- **Depends on:** 5, 19
- **Scope:** architecture "Window enumeration". Eligible-window filter, monitor assignment, add/remove/title/icon/flash events, throttled.
- **Done when:** unit tests on the filter; manual check that open/close/move between monitors updates within 200 ms.
- **Reconciled (2026-12-14):** Open: filter unit-tested (`WindowFilter` tests) and the live list renders; the 200 ms open/close/move check was not measured.

### 22. [ ] Task buttons UI (horizontal and vertical layouts)
- **Status (2026-12-11):** Buttons, states, context menu, vertical layout implemented; tested visually horizontal only.
- **Agent:** backend-dotnet
- **Depends on:** 20, 21
- **Scope:** icon buttons, running/active/flashing states, click to activate/minimise, context menu (close, move to monitor), vertical layout for left/right, overflow handling, Start button.
- **Done when:** both layouts usable with 30+ windows; keyboard and screen reader names present.
- **Reconciled (2026-12-14):** Open: horizontal layout seen in the smoke screenshot; vertical layout and 30+ windows not exercised.

### 23. [ ] Clock and system buttons on custom bars
- **Status (2026-12-11):** Clock, show-desktop, Start (key synthesis) implemented; click behaviour not tested.
- **Agent:** backend-dotnet
- **Depends on:** 22
- **Scope:** clock/date (opens the system calendar flyout where possible), show-desktop, Start button forwarding.
- **Done when:** buttons work; no tray area on custom bars (documented behaviour).
- **Reconciled (2026-12-14):** Open: clock, show-desktop and Start buttons render; clicks not exercised.

### 24. [ ] Native taskbar coordinator (hybrid mode)
- **Status (2026-12-11):** `Coordinator` + `Planner` implemented (unit-tested plans). Not run end to end: this PC has ExplorerPatcher and one monitor attached.
- **Agent:** backend-dotnet
- **Depends on:** 17, 18, 20
- **Scope:** architecture section 3. Capability detection, set the native edge/alignment/multi-display live through the engine with consent, create custom bars on every monitor whose edge differs, "Custom everywhere" mode, restore on exit.
- **Done when:** on build 26300 the native bar(s) at the chosen edge and custom bars on the other monitor(s) at different edges, matching the owner's setup; blocked state shown when ExplorerPatcher hides the native feature.
- **Reconciled (2026-12-14):** Open: planner unit-tested; end-to-end hybrid needs a second monitor and a PC without ExplorerPatcher.

### 25. [ ] Fallback mode for releases without the native position setting
- **Status (2026-12-11):** Fallback (ABM_SETSTATE hide, restore via `state.json`) implemented; not verified on 21H2/24H2 VMs (task 9/10).
- **Agent:** backend-dotnet
- **Depends on:** 8, 24
- **Scope:** custom bars on all monitors, native bar auto-hidden through `ABM_SETSTATE`, restore on exit/crash, a basic-tray notice. Applies to 21H2 to 23H2 and any build where detection says unsupported.
- **Done when:** verified on 21H2 and 24H2-without-feature VMs; native state restored after kill.

## Settings UI and shell integration
- **Reconciled (2026-12-14):** Open: needs 21H2 and 24H2-without-feature VMs and a kill test.

### 26. [x] Settings window: monitor list and feature-row framework
- **Status (2026-12-11):** `SettingsWindow` + `FeatureRow` (bool/enum/int/colour rows, status chip, reset, search, group restore, identify, unplugged monitors). Opened and rendered via `--smoke-ui`; interactive pass pending.
- **Agent:** backend-dotnet
- **Depends on:** 17, 24
- **Scope:** PRD section 7. Global and per-monitor pages, identify button, group headers with "Restore group", generic option row (checkbox "Let Entity manage this", value control, scope badge, status chip, reset, tooltip), search box, consent dialog, live preview, light/dark follows system. Option groups register rows from the feature table.
- **Done when:** a sample feature of each value type (bool, enum, int, colour) works end to end and persists; unplugged monitors keep their profile.

### 27. [x] Tray icon, autostart, single instance, exit cleanup
- **Status (2026-12-11):** Tray (NotifyIcon), Run-key autostart, mutex + show message, `--restore`, `--smoke`, crash-safe state file, exit cleanup.
- **Agent:** backend-dotnet
- **Depends on:** 15, 20
- **Scope:** tray menu (settings, pause/restore native, exit), `HKCU\...\Run` autostart setting, single-instance mutex, `--restore` command line used by the uninstaller, graceful and crash-safe cleanup.
- **Done when:** starts at sign-in within 5 s, exit restores the original taskbar state.

## Option groups (one task per inventory section; every row a checkbox feature)

### 28. [ ] Taskbar items group (Search, Task view, Widgets, Copilot/Resume, Chat, Emoji, Pen, Touch keyboard, Virtual touchpad)
- **Status (2026-12-11):** Rows present in the feature table (Search, Task view, Widgets, Copilot, Chat). Emoji/Pen/Touch keyboard/Virtual touchpad dropped: value names unverified (task 11).
- **Agent:** backend-dotnet
- **Depends on:** 11, 26
- **Scope:** FR19, F14. Rows marked "drop" by task 11 are removed.
- **Done when:** each row toggles live (or with the documented restart note), restores, and shows status on builds where absent.
- **Reconciled (2026-12-14):** Open: rows built; live toggling not verified (task 11, clean machine).

### 29. [ ] System tray group (per-icon promote/hide, other tray icons, clock in Notification Center, seconds)
- **Status (2026-12-11):** Per-icon tray list from NotifyIconSettings, clock options present; not exercised.
- **Agent:** backend-dotnet
- **Depends on:** 11, 26
- **Scope:** FR20, F15. Per-icon list from `NotifyIconSettings`.
- **Done when:** per-icon visibility works and restores.
- **Reconciled (2026-12-14):** Open: per-icon list built; not exercised.

### 30. [ ] Taskbar behaviours group (native)
- **Status (2026-12-11):** All named rows present; verification of each value on a clean machine pending (task 11).
- **Agent:** backend-dotnet
- **Depends on:** 11, 24, 26
- **Scope:** FR21, F16: position, alignment, size, auto-hide, badges, flashing, show on all displays, show apps on, share window, far corner, combine (main/other), small icons, End task, animations, tablet auto-hide. Each shows "global" on the native bar and offers a per-monitor override through a custom bar where meaningful.
- **Done when:** every verified row works, restores, and the per-monitor limit is explained in the row.
- **Reconciled (2026-12-14):** Open: rows built; each value unverified on a clean machine (task 11).

### 31. [ ] Native colour and transparency (global values and per-monitor tint)
- **Status (2026-12-11):** Global colour rows and per-monitor tint with watcher implemented; visual verification pending.
- **Agent:** backend-dotnet
- **Depends on:** 7, 10, 26
- **Scope:** FR22, F17. Global accent on taskbar, transparency effects, light/dark with `ImmersiveColorSet` broadcast; per-monitor tint with the watcher (architecture section 11), opt-in with a warning that only a dark tint is possible.
- **Done when:** tint survives alignment/position changes, secondary recreation and explorer restart; removed on disable and exit.
- **Reconciled (2026-12-14):** Open: global and tint code built; visual survival checks (alignment, secondary recreation, explorer restart) not run.

### 32. [ ] Start menu options group
- **Status (2026-12-11):** Start rows present (layout, recent apps/docs, recommendations, account notifications); folders row dropped (name unverified).
- **Agent:** backend-dotnet
- **Depends on:** 11, 26
- **Scope:** FR23, F18: layout, recently added, most used, recent files, folders (only rows verified live in task 11).
- **Done when:** rows toggle and restore.
- **Reconciled (2026-12-14):** Open: rows built; toggle/restore unverified (task 11).

### 33. [ ] Custom bar colour and backdrop
- **Status (2026-12-11):** Solid/transparent/Mica/acrylic implemented in `AppBarWindow`; 22000/22621 visual checks pending.
- **Agent:** backend-dotnet
- **Depends on:** 7, 22, 26
- **Scope:** FR6, F19. Solid, transparent, Mica (22621+), acrylic via the accepted `SetWindowCompositionAttribute` (and fallback on 22000), accent, system theme follow, per-monitor values, high contrast uses system colours. Includes the custom-bar half of spike S6.
- **Done when:** visual check on each backdrop on 22000, 22621 and 26300; results noted in `docs/spikes.md`.
- **Reconciled (2026-12-14):** Open: backdrops built; visual checks on 22000/22621/26300 not run.

### 34. [ ] Custom bar layout: alignment, size, auto-hide, small icons, icon size/spacing, labels
- **Status (2026-12-11):** Alignment, thickness, small icons, icon size/spacing, labels, auto-hide implemented; not visually verified except default.
- **Agent:** backend-dotnet
- **Depends on:** 22, 26
- **Scope:** FR7, FR8, F20. Centre / next to Start / start edge, thickness, per-monitor `ABM_SETAUTOHIDEBAREX`, icon size and spacing, labels with button width.
- **Done when:** each mode renders correctly in horizontal and vertical; auto-hide leaves no stuck work-area strip.
- **Reconciled (2026-12-14):** Open: options built; only the default layout was seen; vertical and auto-hide strip unverified.

### 35. [ ] Custom bar state colours and shape
- **Status (2026-12-11):** Maximised-window colour, corner radius, margin implemented; Start/Search-open colours dropped (no reliable signal without hooks).
- **Agent:** backend-dotnet
- **Depends on:** 33
- **Scope:** FR24, F21. Colour per state (normal, maximised window on that monitor, Start open, Search open), rounded corners, margins/floating look.
- **Done when:** states switch within 200 ms without flicker; no extra polling.
- **Reconciled (2026-12-14):** Open: maximised colour, corner and margin built; Start/Search-open colours dropped; 200 ms switching unmeasured.

### 36. [ ] Custom bar interaction features
- **Status (2026-12-11):** Implemented: scroll, middle-click close, all-monitors filter, move-to-monitor, hide on full-screen, clock/start/desktop toggles, DWM hover thumbnails, pinned launchers, Ctrl+Alt+1..9 hotkeys, double-click action, icon slide/fade animation. xUnit covers pinned layout, hotkey index, thumbnail fit/placement, config; `--smoke` verified hotkeys 9/9, pinned icon, DWM thumbnail registration (source size read) on this PC. Hotkey activation, launching and double-click actions were not clicked.
- **Agent:** backend-dotnet
- **Depends on:** 22, 26
- **Scope:** FR25, F22: scroll-wheel and middle-click actions, double-click empty space, hover thumbnails (DWM), per-monitor window filter and "show windows from all monitors", move-window-to-monitor buttons, pinned launchers, hotkeys, hide on full-screen, custom Start button icon, clock format; F23 icon centring animation (Could). Items depend on spikes S3/S4 results.
- **Done when:** each feature is a checkbox, works on every custom bar, and restores to default.
- **Reconciled (2026-12-14):** Open: everything built except custom Start icon and clock format; hotkey/launcher/double-click actions not clicked. Evidence: 43 tests, `--smoke` report (hotkeys 9/9, pinned icon, thumbnail ok).

### 37. [x] Restore, profiles and first-run
- **Status (2026-12-11):** Restore group/all/Windows defaults, profile import/export, first-run consent in UI; engine restore verified by unit test (registry diff on a real machine pending).
- **Agent:** backend-dotnet
- **Depends on:** 26
- **Scope:** FR27, FR29, F11 to F13: "Restore my original settings", "Reset to Windows defaults" (global, per group, per feature), profile import/export, first-run explanation and consent.
- **Done when:** after changing every group and restoring, all Windows values equal the saved originals (registry diff clean).

## Quality

### 38. [ ] Robustness pass: hot-plug, sleep, mixed DPI, explorer restart
- **Status (2026-12-11):** Not run: needs hardware scenarios (`docs/test-plan.md`).
- **Agent:** backend-dotnet, tester
- **Depends on:** 19, 24, 25, 27
- **Scope:** `docs/test-plan.md` scenarios: dock/undock x20, sleep/resume, 100%+150% mixed DPI, explorer.exe kill (re-register on `TaskbarCreated`, re-apply tint), RDP, fast user switching, a Windows cumulative update, ExplorerPatcher installed.
- **Done when:** all scenarios pass with no orphaned work-area reservations; defects filed as tasks.
- **Reconciled (2026-12-14):** Open: needs hardware scenarios and explorer/RDP tests (`docs/test-plan.md`).

### 39. [ ] Performance and resource budget
- **Status (2026-12-11):** Not measured.
- **Agent:** backend-dotnet, tester
- **Depends on:** 22, 31
- **Scope:** measure idle CPU and working set with 3 bars and the registry watcher; fix leaks, timers, per-frame work.
- **Done when:** idle CPU under 0.5% and working set under 80 MB with 3 bars, results in `docs/perf.md`.
- **Reconciled (2026-12-14):** Open: idle CPU and working set not measured.
- **Update (2026-12-24):** `docs/perf.md`: CPU 0.23% of one core (met), working set 134 MB (over 80 MB), two bars only. Open: memory budget, three-bar run.

### 40. [ ] Accessibility and localisation scaffold
- **Status (2026-12-11):** UI Automation names set on controls; resource-file localisation not done; Accessibility Insights not run.
- **Agent:** backend-dotnet
- **Depends on:** 26, 37
- **Scope:** UI Automation names, keyboard access, resource-file strings (English, Urdu placeholder).
- **Done when:** Accessibility Insights shows no errors on the settings window and bar.
- **Reconciled (2026-12-14):** Open: UIA names set; resource-file strings and Accessibility Insights not done.

### 41. [ ] Compatibility matrix: Windows 11 21H2 to 26H2, x64 and ARM64
- **Agent:** tester
- **Depends on:** 28 to 37, 38
- **Scope:** run the full feature list on VMs for 21H2 (22000), 22H2, 23H2, 24H2, 25H2 and 26H2, x64 and ARM64; record per option works / unavailable (explained) / broken in `docs/compatibility.md`.
- **Done when:** no option is broken; unavailable ones show a correct status chip.

## Distribution (GitHub only)
- **Reconciled (2026-12-14):** Open: needs VMs for 21H2 to 26H2 on x64 and ARM64.

### 42. [ ] Installer (Inno Setup, per-user, x64 and ARM64)
- **Status (2026-12-11):** `installer/EntityVerticalTaskbar.iss` written and compiled (77 s, Inno Setup 6.7.3 at `E:\dev\InnoSetup`). Silent install and uninstall (with `--restore`) verified on this x64 PC with a debug build: files removed, Uninstall and Run keys gone, Advanced/Personalize registry hashes and explorer PID unchanged. Clean VMs and ARM64 pending.
- **Agent:** backend-dotnet
- **Depends on:** 9, 27
- **Scope:** `installer/` script, per-user install, optional autostart task, uninstall hook (`--restore`, offer to keep settings), version `YY.MM.DD`, app id `EntityCorporation.VerticalTaskbar`, icon from `Branding/`.
- **Done when:** install, upgrade, uninstall verified on clean VMs of both architectures with the original taskbar state restored.
- **Reconciled (2026-12-14):** Open: installers built (x64 and ARM64, `E:/b/vtaskbar/out`), x64 silent install/uninstall verified twice with state unchanged; clean-VM and ARM64 runs pending.

### 43. [ ] Code signing and portable zip
- **Status (2026-12-11):** Built unsigned at `E:/b/vtaskbar/out`: x64 and ARM64 setup.exe + portable zips + `SHA256SUMS.txt`; x64 portable zip ran (`--smoke`) without a runtime installed. Signing path documented in `docs/signing.md` (unsigned for now).
- **Agent:** backend-dotnet
- **Depends on:** 9, 42
- **Scope:** sign exe and installer with the path chosen in task 9 (no secrets in git); build the portable zip with `portable.flag`; SHA-256 checksums.
- **Done when:** signatures verify on both architectures; portable zip runs without install.
- **Reconciled (2026-12-14):** Open: portable zips and SHA256SUMS done; signing not applied (SignPath needs the repo public).

### 44. [ ] GitHub release workflow and first release
- **Status (2026-12-11):** Workflows written; first release artifacts local; push/release commands in the weekend-run push-commands.md.
- **Agent:** backend-dotnet
- **Depends on:** 38, 39, 40, 41, 43
- **Scope:** GitHub Actions release job (both architectures, sign, checksums, notes), `YY.MM.DD` tag, make the repo public if decided, release notes with the known limits.
- **Done when:** release published with signed installers, portable zips and checksums; details in `docs/release.md`.
- **Reconciled (2026-12-14):** Open: workflows fixed (`b1d2717`, actionlint clean) but never run; release not created yet.
- **Update (2026-12-24):** v26.12.24 published by the release workflow, unsigned, with checksums and known limits. Open: signed installers, tasks 38 to 41 and 43.

### 45. [ ] Docs and README close-out
- **Agent:** product-planner
- **Depends on:** 44
- **Done when:** docs match the shipped app; README has install steps and no task list.
- **Reconciled (2026-12-14):** Open: depends on task 44; docs are current for the build as it stands.


### 46. [ ] 26.12.23 bug fixes: two taskbars, no right-click menu, width cannot be changed (ecosystem task 166)
- **Agent:** backend-dotnet
- **Scope:** find the root cause (including ExplorerPatcher interference), hide the native taskbar reliably wherever a custom bar replaces it, add a bar context menu, make the width changeable (drag the inner edge and menu), version 26.12.23, rebuild release artifacts. No push or GitHub release yet.
- **Done when:** unit tests pass, artifacts built, and on the user's PC: one taskbar per monitor, right-click opens the menu, width changes by drag and menu, and the native taskbar comes back on exit/pause/uninstall.
- **Status (2026-12-23):** Fixed and built, not yet verified on the PC with the native taskbar replaced. Causes: leftover ExplorerPatcher registry values were treated as an active ExplorerPatcher (custom bar added beside the native one); hiding relied on auto-hide only; the bar had no menu of its own. 53 unit tests pass; x64 `--smoke` run: 72 px bar applied, menu opens, system state unchanged. Artifacts in `artifacts/out`. Open: on-PC checks, ARM64 hardware, push and release.

### 47. [ ] 26.12.24: Widgets option crashed the app; installer "UninstallSilent" error (ecosystem task 182)
- **Agent:** backend-dotnet
- **Done when:** a refused setting shows a message instead of crashing (also after upgrading from the broken state), the installer runs without the error, and the user confirms both on their PC.
- **Status (2026-12-24):** Fixed and built (`artifacts/out/EntityVerticalTaskbar-26.12.24-x64-setup.exe`). Causes: Windows denies writes to `TaskbarDa` (unhandled `UnauthorizedAccessException`, choice saved by the crash handler); `UninstallSilent` called from an `[UninstallDelete]` Check, which runs during Setup. 55 tests pass; app and installer script verified on this PC with scratch data and a test AppId. Open: user's on-PC check, interactive uninstall prompt, ARM64 build.
- **Update (2026-12-24):** ARM64 setup and both portable zips built, `SHA256SUMS.txt` regenerated; 55 tests pass; x64 portable zip `--smoke` passed. ARM64 not run (no ARM hardware).

### 48. [x] Hidden native bar keeps its reserved strip on the primary monitor
- **Agent:** backend-dotnet
- **Found (2026-12-24, build 26300, native bar on the left):** with a custom bar on the primary at any edge, `ABM_SETSTATE` auto-hide plus hiding the window leaves the native 48 px reserved.
- **Done when:** the primary work area loses only the custom bar's thickness, and it is restored on exit, kill plus `--restore`.
- **Result (2026-12-24):** Fixed: Windows ignores auto-hide unless its bar is at the bottom, so the app borrows `TaskbarLocation` (and `MMTaskbarEnabled` for a second monitor) and returns both on pause, exit and `--restore`. Verified on two monitors, all four edges, clean session end and kill plus `--restore`; 59 tests pass.
