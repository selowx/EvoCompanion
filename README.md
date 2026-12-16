<div align="center">

<img src="docs/assets/logo.png" width="96" height="96" alt="EvoCompanion Logo" />

# EvoCompanion

**Modular read-only telemetry companion, realistic TCU autoshifter, auto turn blinker, and 333 Hz FFB toolkit for Assetto Corsa EVO.**

[![Release](https://img.shields.io/github/v/release/selowx/EvoCompanion?include_prereleases&style=for-the-badge&color=E10600)](https://github.com/selowx/EvoCompanion/releases/latest)
[![Platform](https://img.shields.io/badge/platform-Windows%2010%20%2F%2011%20x64-1c202a?style=for-the-badge)](https://github.com/selowx/EvoCompanion/releases)
[![CI](https://img.shields.io/github/actions/workflow/status/selowx/EvoCompanion/ci.yml?branch=main&style=for-the-badge&label=CI)](https://github.com/selowx/EvoCompanion/actions/workflows/ci.yml)
[![.NET](https://img.shields.io/badge/.NET-10-512BD4?style=for-the-badge&logo=dotnet&logoColor=white)](https://dotnet.microsoft.com/)
[![License](https://img.shields.io/badge/License-MIT-3BD671?style=for-the-badge)](./LICENSE)

[Download](#installation) · [Features](#features) · [Architecture](#architecture) · [Repository Structure](#repository-structure) · [Build from Source](#development--build) · [Changelog](./docs/CHANGELOG.md)

<br />

<img src="docs/assets/preview.png" width="880" alt="EvoCompanion Desktop Preview" />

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

### Realistic Automatic Transmission (`tcu`)
- **Load-Based Shift Maps:** `Comfort`, `Sport`, and `Track` presets with per-mode **Aggressiveness Offset** (`-15%` to `+15%`), editable 5-point curves, hysteresis, and anti-hunting dwell timers.
- **Wide-Vehicle Intelligence:** Automatic GT/Race car classifier (`CarCategoryClassifier`) enables TCU on road/supercars and stays off on dedicated GT/Cup/Formula race cars & 1-speed EVs, paired with an online 12-gear ratio learner.
- **Real-World Driving Physics:** AC EVO **Drive Mode Sync**, optional **ZF8 Adaptive Mode**, sustained highway cruise overdrive bias, squat-compensated road grade bias, multi-gear kickdown with over-rev protection, cornering/lift-off holds, all-4-wheel + TC slip/drift protection, and braking downshifts with ABS guard.
- **Paddle & H-Shifter Integration:** Temporary paddle override (`ManualTemp`) with live countdown, 97.5% redline + anti-lug guard, and `1.5 s` Right-Paddle hold back to Auto; pure `ManualLocked`; H-shifter **Auto-Yield** and **PRND** selector modes; Sequential and vJoy Direct-Slot output modes.

### Auto Turn Indicator Canceller (`blinker`)
- **Mechanical Stalk Simulation:** Configurable **Arm** (`50°`) and **Return** (`18°`) angles with arm dwell and online steering-lock estimation across road and race racks.
- **Native Telemetry + Shadow Fallback:** Reads AC EVO's live indicator telemetry automatically, with a physical-button shadow fallback if telemetry isn't available.
- **Highway & Safety Handling:** Optional **Comfort** motorway lane-change auto-cancel, clean rapid Left ↔ Right switching, and full **Hazard Light** protection.

### Force Feedback Helpers (`ffb`)
- **333 Hz Clipping Monitor:** Instant load bar, floating white peak-hold tick, vertical `95%` clip marker, and 5 s / session / filtered clip percentages.
- **Outlier-Filtered Auto-Gain Advisor:** Filters crashes, wall hits, and extreme kerbs using a 4-trigger Impact Detector, centered Hampel spike filter, and straight-line active-load gate, with live auto-sync to AC EVO's per-car FFB multiplier.
- **Calibration & Optional Nudger:** Non-modal Calibration Wizard and an optional safe-moment **Hotkey Nudger** (`±30%` session cap, off by default).

### Click-Through HUD Overlays & Passive Hardware
- **Motorsport Carbon HUD Suite:** Three focus-safe overlays (**TCU Gear + Live RPM Shift Bar + Manual Countdown**, **Vector Turn Indicator + Arm Progress**, **FFB Clipping Meter**) using `WS_EX_LAYERED | WS_EX_TRANSPARENT | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW`.
- **Smart Visibility & Precision Edit Mode:** **Live-only** menu/pause hiding, optional Blinker auto-hide when OFF, live Opacity/Scale sliders, `20 px` snap grid with center crosshairs, arrow-key pixel nudging, and global `ESC` to lock.
- **Passive Hardware & Unified Kill Switch:** `Background | NonExclusive` DirectInput reader (excludes `vJoy` to prevent loops), low-level keyboard hook (`LLKHF_INJECTED` ignored), filtered 1-click `Bind` / `Bind Key` UI, and a unified top-bar **Outputs Active / OUTPUTS PAUSED** safety switch with fail-safe `ReleaseAll()`.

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

### Configuration & Profiles

Settings and per-car profiles are stored as JSON in `%APPDATA%\EvoCompanion\`:
- `settings.json` — global app settings, overlay layout, and module defaults
- `bindings.json` — logical input and output bindings
- `cars/<carId>.json` — automatic per-car overrides, learned TCU gear ratios, and FFB notes

### Credits & License

AC EVO shared memory struct reference (`docs/acevo/acevo_shared_memory_wrapper.hpp`) is sourced from [dSyncro/acevo-shared-memory](https://github.com/dSyncro/acevo-shared-memory) (MIT). Built with .NET 10, WPF, CommunityToolkit.Mvvm, ScottPlot, Vortice.Windows, CsWin32, and Serilog.

Released under the [MIT License](./LICENSE). *EvoCompanion is an independent community project and is not affiliated with Kunos Simulazioni or 505 Games.*
