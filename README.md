# EvoCompanion

[![CI](https://github.com/selowx/EvoCompanion/actions/workflows/ci.yml/badge.svg)](https://github.com/selowx/EvoCompanion/actions/workflows/ci.yml)
[![Release](https://img.shields.io/github/v/release/selowx/EvoCompanion?include_prereleases&color=E10600)](https://github.com/selowx/EvoCompanion/releases)
[![License: MIT](https://img.shields.io/badge/License-MIT-3BD671.svg)](LICENSE)
[![Website](https://img.shields.io/badge/Docs-GitHub%20Pages-181C25.svg)](https://selowx.github.io/EvoCompanion/)

A modular, low-latency Windows desktop companion application for **Assetto Corsa EVO** (.NET 10 / WPF), built around strict read-only telemetry safety, passive hardware integration, and focus-safe click-through HUD overlays.

> **Project Website & Setup Guide:** [selowx.github.io/EvoCompanion](https://selowx.github.io/EvoCompanion/)

---

## Features & Modules

### 1. Realistic Automatic Transmission (`tcu`)
- **Load-Based Shift Maps:** Comfort, Sport, and Track presets with per-mode **Aggressiveness Offset** (`-15%` to `+15%`), editable 5-point curves, anti-hunting hysteresis, and dwell timers.
- **Wide-Vehicle Intelligence:** Automatic GT/Race car classifier (`CarCategoryClassifier`) enables TCU on road/supercars and auto-disables on dedicated GT/Cup/Formula race cars & 1-speed EVs. Online 12-gear ratio learner with per-car persistence.
- **Real-World Driving Physics:**
  - AC EVO in-game **Drive Mode Sync** (automatically follows Comfort/Sport/Track modes) + optional **ZF8 Adaptive Mode**.
  - **Sustained Highway Cruising** overdrive bias and squat/dive-compensated **Road Grade** (uphill/downhill) compensation.
  - Multi-gear **Kickdown** with money-shift over-rev protection, speed/lock-scaled **Cornering & Lift-Off Holds**, all-4-wheel + TC **Wheelspin/Drift** protection, and braking downshifts with ABS/lockup guard.
- **Full Hardware Integration:**
  - **Paddle Override (`ManualTemp` / `ManualLocked`):** Temporary override with live countdown, engine-scaled anti-lug & 97.5% redline guard, hold-Right-Paddle (`1.5 s`) instant return to Auto, and pure manual in Locked Manual.
  - **H-Shifter Support:** **Auto-Yield** (pauses auto-shifting whenever a gate is engaged) and **PRND** selector mapping, plus Sequential and vJoy Direct-Slot output modes.

### 2. Auto Turn Indicator Canceller (`blinker`)
- Realistic steering-column self-cancelling stalk simulation with configurable **Arm** (`50°`) and **Return** (`18°`) angles, online steering-lock estimation, arm dwell, optional **Comfort Lane-Change** auto-cancel, and full **Hazard Light** protection.
- Reads AC EVO's native live indicator telemetry with an automatic physical-button shadow fallback.

### 3. Force Feedback Helpers (`ffb`)
- **333 Hz Live Clipping Monitor:** Instant load bar, floating white peak-hold tick, vertical `95%` clip marker, and 5 s / session / filtered clip percentages.
- **Outlier-Filtered Auto-Gain Advisor:** Filters crashes, wall hits, and extreme kerbs via a 4-trigger Impact Detector + centered Hampel spike filter + straight-line active-load gate, with automatic live sync to AC EVO's per-car FFB multiplier.
- **Optional Hotkey Nudger & Calibration Wizard:** Off by default; safe-moment gated (pit/stopped or optional straightaways) with a ±30% session safety cap.

### 4. Click-Through HUD Overlays
- Three cohesive Motorsport Carbon overlays (**TCU Gear + RPM Shift Bar + Manual Countdown**, **Vector Turn Indicator + Arm Progress**, **FFB Clipping Meter + 95% Marker & Peak Needle**).
- Focus-safe (`WS_EX_LAYERED | WS_EX_TRANSPARENT | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW`), **Live-only** menu/pause hiding, optional **Blinker auto-hide when OFF**, **Edit Layout** with `20 px` snap grid, center crosshairs, arrow-key pixel nudging, and global `ESC` to lock.

---

## Quick Start (For Drivers)

1. Download **`EvoCompanion-win-x64.zip`** from the [Releases](https://github.com/selowx/EvoCompanion/releases) page and extract it anywhere (no .NET runtime install required).
2. Run **`EvoCompanion.App.exe`** (safe to launch before or after Assetto Corsa EVO).
3. Open **Setup & Logs → Setup** — live readiness badges highlight any missing essential bindings with 1-click **Open Bindings** links:
   - **TCU:** Disable AC EVO's built-in Automatic Gearbox assist, then bind `Shift Up` and `Shift Down` outputs to your AC EVO shift keys.
   - **Turn Blinker:** Bind `Cancel Left` and `Cancel Right` outputs to your AC EVO indicator keys.
   - **FFB Helpers:** Ready out of the box (no bindings required unless enabling the Hotkey Nudger).
4. *(Optional)* Run Assetto Corsa EVO in **Borderless** or **Windowed** mode if you want click-through HUD overlays on screen.

---

## Safety Architecture

- **Strictly Read-Only Shared Memory:** Opens `Local\acevo_pmf_physics`, `Local\acevo_pmf_graphics`, and `Local\acevo_pmf_static` exclusively with `MemoryMappedFileRights.Read` after `AssettoCorsaEVO` is detected running. Never pre-creates maps. Enforced in CI by `ForbiddenApiTests`.
- **Zero Game Tampering:** No DLL injection, no process hooks, no memory writes, and no edits inside the AC EVO install directory.
- **Passive Hardware Reading:** DirectInput devices open in `Background | NonExclusive` mode only (never creates FFB effects or interferes with wheelbase FFB). `vJoy` devices are excluded from listening to prevent feedback loops.
- **Single Gated Output Path:** All emissions pass through `ActionDispatcher` gates (Unified Outputs Active / Kill Switch, Game Live & Fresh, Foreground check for keyboard `SendInput`, per-action rate limits) with fail-safe `ReleaseAll()` on exit, crash, module fault, or kill switch.

---

## Building from Source (Developers)

**Prerequisites:** Windows 10/11 (x64) and [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).
*(Optional)* [vJoy](https://github.com/BrunnerInnovation/vJoy) if you want virtual gamepad button/axis outputs (place `vJoyInterface.dll` in `lib/vjoy/` or install system-wide). Keyboard `SendInput` works without vJoy.

```powershell
# Build with warnings-as-errors and run all automated unit + architecture tests
./build.ps1

# Run the 10-virtual-hour soak test across all 3 modules
dotnet test -c Release --filter "Category=Soak"

# Full build + soak test + single-file self-contained zip to artifacts/
./build/publish.ps1
```

### CLI Tools
```powershell
dotnet run --project tools/EvoCompanion.Probe                  # Live AC EVO shared memory probe
dotnet run --project tools/EvoCompanion.Probe -- --inputs      # Passive DirectInput & keyboard monitor
dotnet run --project tools/EvoCompanion.DevHost -- --scenario lap --modules tcu,blinker,ffb --fast
```

### Configuration & Profiles
Stored as JSON in `%APPDATA%\EvoCompanion\`:
- `settings.json` — global settings, overlay layout, and module defaults
- `bindings.json` — logical input & output bindings
- `cars/<carId>.json` — automatic per-car overrides, learned TCU gear ratios, and FFB notes

See [ARCHITECTURE.md](ARCHITECTURE.md), [docs/LIVE_VALIDATION.md](docs/LIVE_VALIDATION.md), and [docs/CHANGELOG.md](docs/CHANGELOG.md) for architecture details and release history.

---

## Credits & License

- AC EVO shared memory C++ header (`docs/acevo/acevo_shared_memory_wrapper.hpp`) sourced from [dSyncro/acevo-shared-memory](https://github.com/dSyncro/acevo-shared-memory) (MIT).
- Built with .NET 10, WPF, [CommunityToolkit.Mvvm](https://github.com/CommunityToolkit/dotnet), [ScottPlot](https://scottplot.net/), [Vortice.Windows](https://github.com/amerkoleci/Vortice.Windows), [CsWin32](https://github.com/microsoft/CsWin32), and [Serilog](https://serilog.net/).
- Released under the [MIT License](LICENSE). *EvoCompanion is an independent community project and is not affiliated with Kunos Simulazioni or 505 Games.*
