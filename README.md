# TG Launcher

**TG Launcher** is a Windows app that installs, updates and removes Vietnamese translations for PC games — safely, with backups, and without touching anything it did not put there.

Pick a game, point the launcher at its install folder, and click install. When a new translation version is published, the launcher tells you on start-up and updates it in place: no need to download a new installer.

![Game details](docs/screenshots/game-details.png)

## Features

- **One place for every translation** — a library of supported and upcoming games, with search (accent-insensitive, short aliases like `pz2`), filters and sorting.
- **Safe install / update / uninstall** — every original game file is backed up and verified by SHA-256 before it is replaced; uninstall restores exactly those originals.
- **Clear status per game** — not installed, installed, update available, damaged, or *game updated, waiting for a new translation* (the launcher refuses to install an old translation over a newer game build).
- **Translations update over the internet** — the launcher reads a package catalog from this repository's [`packages`](https://github.com/TruongGiangg/GameTranslationLauncher/releases/tag/packages) release. Downloads are size- and hash-checked and safely extracted before anything is installed. Offline, the bundled packages keep working.
- **Launcher self-update** — new launcher versions are announced from [GitHub Releases](https://github.com/TruongGiangg/GameTranslationLauncher/releases/latest).
- **Self-contained** — ships its own .NET runtime; no SDK or runtime to install.

| Game library | Path of Exile 2 |
|---|---|
| ![Game library](docs/screenshots/game-library.png) | ![Path of Exile 2](docs/screenshots/path-of-exile-2.png) |

## Translated games

Path of Exile 2 (standalone and Steam/Epic), No Rest for the Wicked, Planet Zoo 2, Crimson Moon, Tiny Eden, The Witcher 3: Wild Hunt — plus more listed as *coming soon* in the app.

## Install

1. Download `TGLauncherSetup.exe` from the [latest release](https://github.com/TruongGiangg/GameTranslationLauncher/releases/latest) (Windows 10/11, 64-bit).
2. Run it, then open **TG Launcher** from the Desktop or Start menu.
3. Select a game, choose its install folder, and click install. Close the game first.

Uninstalling the launcher does not delete `%LOCALAPPDATA%\GameTranslationLauncher`: it holds the receipts and backups needed to restore your game files.

> Modifying game files can be against a game's terms of service. Use translations at your own risk.

## For developers

Requirements: Windows, .NET 10 SDK. Optional: Advanced Installer 21.2 for the installer.

```powershell
dotnet build GameTranslationLauncher.sln
dotnet test GameTranslationLauncher.sln --no-build
.\Publish-App.ps1        # self-contained app -> App/TGLauncher.exe
.\Build-Installer.ps1    # installer -> Installer/TGLauncherSetup-<version>.exe
```

The version comes from `<Version>` in `src/GameTranslationLauncher.Wpf/GameTranslationLauncher.Wpf.csproj`.

```text
src/
  GameTranslationLauncher.Domain/          packages, detection, installation models
  GameTranslationLauncher.Application/     use cases: catalog, status, install/update/uninstall plans
  GameTranslationLauncher.Infrastructure/  file system, ggpk container patching, GitHub catalog/updates
  GameTranslationLauncher.Wpf/             WPF + MVVM user interface
tests/                                     MSTest projects for Application and Infrastructure
contracts/                                 JSON schemas: package manifest, installation receipt, settings
```

Project documents (Vietnamese): [WORKFLOW.md](WORKFLOW.md) (process and status), [RULES.md](RULES.md) (coding rules), [DESIGN.md](DESIGN.md) (architecture and install flow), [docs/remote-packages.md](docs/remote-packages.md) (publishing translation packages).
