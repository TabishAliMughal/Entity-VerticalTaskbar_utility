# Entity Vertical Taskbar

A free, open-source (MIT) Windows 11 utility that sets the taskbar position (left, right, top, bottom), colour, transparency and icon alignment separately for every attached monitor, and exposes every taskbar, tray and Start option Windows offers as a checkbox you can turn on, change or restore. No DLL injection, no explorer patching. Distributed as signed installers and a portable zip on GitHub releases (not on the Microsoft Store).

Status: In development (planning complete). No app code yet; the docs live in the Entity root repo (TabishAliMughal/Entity) at `Utilities/Entity-VerticalTaskbar_utility/docs/`; the technical spikes in `docs/spikes.md` are partly done (S1, S2, S6 native part).

Supports every Windows 11 release (21H2 onwards), x64 and ARM64. App id: `EntityCorporation.VerticalTaskbar`.

Stack: C# / .NET 10 LTS, WPF, Win32 interop (P/Invoke), Inno Setup installer.

## Docs
- [PRD](docs/PRD.md)
- [Requirements](docs/requirements.md)
- [Architecture](docs/architecture.md)
- [Spikes (technical unknowns with results)](docs/spikes.md)
- [Feature inventory (every option, one checkbox each)](docs/feature-inventory.md)
- [Release plan and build sequence](docs/roadmap.md)
- [Competitor and technical analysis](docs/competitor-analysis.md)

## Setup
Prerequisites: Windows 11, .NET 10 SDK, `dotnet` CLI or Visual Studio, Inno Setup 6 (installer only).

Commands: TBD until the setup tasks run.

## Licence

MIT, see [LICENSE](LICENSE). Copyright (c) 2026 Entity Corporation.
