<div align="center">

<img src="docs/assets/logo.svg" width="96" height="96" alt="EvoCompanion Logo" />

# EvoCompanion

**Modular read-only telemetry companion, realistic TCU autoshifter, auto turn blinker, and 333 Hz FFB toolkit for Assetto Corsa EVO.**

[![Release](https://img.shields.io/github/v/release/selowx/EvoCompanion?include_prereleases&style=for-the-badge&color=E10600)](https://github.com/selowx/EvoCompanion/releases/latest)
[![Platform](https://img.shields.io/badge/platform-Windows%2010%20%2F%2011%20x64-1c202a?style=for-the-badge)](https://github.com/selowx/EvoCompanion/releases)
[![CI](https://img.shields.io/github/actions/workflow/status/selowx/EvoCompanion/ci.yml?branch=main&style=for-the-badge&label=CI)](https://github.com/selowx/EvoCompanion/actions/workflows/ci.yml)
[![.NET](https://img.shields.io/badge/.NET-10-512BD4?style=for-the-badge&logo=dotnet&logoColor=white)](https://dotnet.microsoft.com/)
[![License](https://img.shields.io/badge/License-MIT-3BD671?style=for-the-badge)](./LICENSE)

[Download](#installation) · [Features](#features) · [Architecture](#architecture) · [Repository Structure](#repository-structure) · [Build from Source](#development--build) · [Changelog](./docs/CHANGELOG.md)

</div>

---

## Installation

1. Open the [GitHub Releases](https://github.com/selowx/EvoCompanion/releases/latest) page.
2. Download the self-contained archive (`EvoCompanion-win-x64.zip`) under **Assets** and extract it anywhere.
3. Run **`EvoCompanion.App.exe`** (safe to launch before or after Assetto Corsa EVO) and check **Setup & Logs → Setup** for live essential-binding readiness badges.

> [!NOTE]
> No .NET runtime install is required for the release `.zip`. Keyboard `SendInput` outputs work out of the box without vJoy; install [vJoy](https://github.com/BrunnerInnovation/vJoy) only if you want virtual gamepad outputs or H-shifter Direct-Slot mode. Click-through HUD overlays require AC EVO in **Borderless** or **Windowed** display mode.

---

## Features

| Module | Capabilities |
| :--- | :--- |
| **TCU Autoshifter (`tcu`)** | Load-based `Comfort` / `Sport` / `Track` shift maps with per-mode **Aggressiveness Offset** (`-15%` to `+15%`), editable 5-point curves, anti-hunting hysteresis, automatic GT/Race car classifier (`CarCategoryClassifier`), AC EVO **Drive Mode Sync**, **ZF8 Adaptive Mode**, sustained highway cruise bias, squat-compensated road grade bias, online 12-gear ratio learner, multi-gear kickdown with over-rev guard, paddle Tiptronic override (`ManualTemp` with countdown + redline/anti-lug guard, `1.5 s` Right-Paddle hold back to Auto, pure `ManualLocked`), and H-shifter **Auto-Yield** / **PRND** selector support. |
| **Turn Blinker (`blinker`)** | Realistic steering-column self-cancelling stalk simulation with configurable **Arm** (`50°`) and **Return** (`18°`) angles, arm dwell, live steering-lock estimation, optional **Comfort** motorway lane-change auto-cancel, and full **Hazard** protection. Uses AC EVO's native live indicator telemetry with an automatic physical-button shadow fallback. |
| **FFB Helpers (`ffb`)** | `333 Hz` clipping monitor (instant load, floating peak-hold needle, `95%` clip marker, 5 s / session / filtered clip %), outlier-filtered **Auto-Gain** advisor (4-trigger impact detector + centered Hampel kerb filter + straight-line active-load gate), live AC EVO per-car FFB gain auto-sync, non-modal Calibration Wizard, and optional safe-moment **Hotkey Nudger** (`±30%` session cap, off by default). |
| **Click-Through HUD Overlays** | Three cohesive Motorsport Carbon overlays (**TCU Gear + RPM Shift Bar + Manual Countdown**, **Vector Turn Indicator + Arm Progress**, **FFB Clipping Meter**) using `WS_EX_LAYERED \| WS_EX_TRANSPARENT \| WS_EX_NOACTIVATE \| WS_EX_TOOLWINDOW`. Supports **Live-only** menu/pause hiding, optional Blinker auto-hide when OFF, live Opacity/Scale sliders, `20 px` alignment grid with center crosshairs, arrow-key pixel nudging, and global `ESC` to lock. |
| **Bindings & Passive Hardware** | Passive `Background \| NonExclusive` DirectInput reader (wheelbases, paddles, H-shifters, button boxes; excludes `vJoy` inputs to prevent loops) + low-level keyboard hook (`LLKHF_INJECTED` ignored). Clean filtered binding UI with 1-click `Bind` / `Bind Key` learning and optional inline `vJoy` button/axis assignment. |
| **Safety & Per-Car Profiles** | Unified top-bar **Outputs Active / OUTPUTS PAUSED** kill switch, gated `ActionDispatcher` (Live & Fresh, Foreground check for `SendInput`, per-action rate limits), fail-safe `ReleaseAll()` on exit/crash/module fault, and JSON persistence in `%APPDATA%\EvoCompanion\` (`settings.json`, `bindings.json`, `cars/<carId>.json`). |

> [!IMPORTANT]
> EvoCompanion opens AC EVO shared memory strictly **read-only** (`MemoryMappedFileRights.Read`) only after `AssettoCorsaEVO` is running, never pre-creates mappings, never injects DLLs or modifies game files, and never locks DirectInput FFB devices. Enforced automatically on every build by `ForbiddenApiTests`.

---

## Architecture

```mermaid
flowchart LR
    Game["AC EVO Shared Memory (Read-Only PMF)"] -->|120 Hz / 333 Hz| Telemetry["Telemetry.AcEvo / Telemetry.Mock"]
    HW["Wheel / Paddles / H-Shifter / Keyboard (Passive)"] -->|Non-Exclusive DI + Hook| Input["Input.Windows"]
    Telemetry -->|Normalized TelemetryFrame| Core["EvoCompanion.Core (Hub, Bus, ModuleHost)"]
    Input -->|LogicalInputEvent| Core
    Core --> TCU["Modules.Tcu"]
    Core --> Blinker["Modules.Blinker"]
    Core --> FFB["Modules.Ffb"]
    TCU & Blinker & FFB -->|IActionSink| Dispatch["Gated ActionDispatcher (SendInput / vJoy)"]
    Core -->|Immutable Diagnostics| UI["WPF Motorsport Shell & Click-Through Overlays"]
```

---

## Repository Structure

```text
EvoCompanion/
├── src/
│   ├── EvoCompanion.Core/             # Pure contracts, TelemetryHub, ModuleHost, ActionDispatcher, Config
│   ├── EvoCompanion.Telemetry.AcEvo/  # Read-only AC EVO shared memory interop, process watcher & mapper
│   ├── EvoCompanion.Telemetry.Mock/   # Synthetic drivetrain, offline test scenarios & JSONL replay
│   ├── EvoCompanion.Input.Windows/    # Passive DirectInput, low-level keyboard hook, SendInput & vJoy emitters
│   ├── EvoCompanion.UI.Abstractions/  # Module UI & overlay widget registration contracts
│   ├── EvoCompanion.Modules.Tcu/      # Automatic transmission logic, ratio learner, WPF UI & Gear HUD widget
│   ├── EvoCompanion.Modules.Blinker/  # Self-cancelling stalk logic, shadow tracker, WPF UI & Blinker widget
│   ├── EvoCompanion.Modules.Ffb/      # 333 Hz clip monitor, Hampel/impact filters, Auto-Gain & FFB widget
│   └── EvoCompanion.App/              # WPF Motorsport Carbon shell, overlay manager & single-instance bootstrap
├── tools/
│   ├── EvoCompanion.Probe/            # Live AC EVO shared memory, DirectInput & output CLI probe
│   └── EvoCompanion.DevHost/          # Headless Mock / Replay module host CLI
├── tests/                             # 243 automated unit, golden-trace, soak & architecture guardrail tests
├── docs/
│   ├── acevo/                         # MIT-sourced AC EVO C++ header & live field verification report
│   ├── specs/                         # Algorithm & state-machine specs (TCU, Blinker, FFB)
│   ├── LIVE_VALIDATION.md             # In-game validation checklist
│   └── CHANGELOG.md                   # Chronological release history
├── build/publish.ps1                  # Full build + 10-hour virtual soak test + self-contained win-x64 zip
├── ARCHITECTURE.md                    # System architecture & module authoring guide
└── build.ps1                          # Build (-warnaserror) + automated test suite
```

---

## Development & Build

### Prerequisites

- **Windows 10/11 (x64)**
- **[.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)**
- *(Optional)* **[vJoy](https://github.com/BrunnerInnovation/vJoy)** (`vJoyInterface.dll` in `lib/vjoy/` or installed system-wide) for virtual gamepad output testing

### Commands

```powershell
# Build with warnings-as-errors and run all 243 automated unit + architecture tests
./build.ps1

# Run the 10-virtual-hour soak test across all 3 modules
dotnet test -c Release --filter "Category=Soak"

# Build, soak-test, and package self-contained win-x64 release zip to artifacts/
./build/publish.ps1

# Live AC EVO telemetry & passive hardware CLI probe
dotnet run --project tools/EvoCompanion.Probe
dotnet run --project tools/EvoCompanion.Probe -- --inputs

# Headless Mock / Replay runner
dotnet run --project tools/EvoCompanion.DevHost -- --scenario lap --modules tcu,blinker,ffb --fast
```

### Credits & License

AC EVO shared memory struct reference (`docs/acevo/acevo_shared_memory_wrapper.hpp`) is sourced from [dSyncro/acevo-shared-memory](https://github.com/dSyncro/acevo-shared-memory) (MIT). Built with .NET 10, WPF, CommunityToolkit.Mvvm, ScottPlot, Vortice.Windows, CsWin32, and Serilog.

Released under the [MIT License](./LICENSE). *EvoCompanion is an independent community project and is not affiliated with Kunos Simulazioni or 505 Games.*
