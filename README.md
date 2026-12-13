# EvoCompanion

A modular, low-latency Windows desktop companion application for **Assetto Corsa EVO** (.NET 10 / WPF), designed around strict read-only telemetry safety and passive hardware integration.

## Modules

1. **Automatic Transmission (`tcu`)**
   - Load-based upshift/downshift maps (Comfort, Sport, Track presets + editable curves) with hysteresis and anti-hunting timers.
   - Online gear-ratio learner with per-car persistence, over-rev protection, kickdown multi-gear downshifts, mid-corner/lift-off holds, wheelspin & drift protection, and braking downshifts with ABS guard.
   - Paddle-shifter Tiptronic override (`ManualTemp` / `ManualLocked`), H-shifter **Auto-Yield** and **PRND** selector modes, sequential and direct-slot output modes.
2. **Auto Turn Indicator Canceller (`blinker`)**
   - Realistic mechanical steering-column stalk cancellation with configurable arm/return thresholds, arm dwell, steering-lock scaling, optional comfort lane-change auto-cancel, and hazard protection.
   - Uses AC EVO's native live indicator telemetry with an automatic physical-button shadow fallback.
3. **Force Feedback Helpers (`ffb`)**
   - Real-time 333 Hz clipping monitor (instant 50 ms max, 1.5 s peak hold with 0.5/s decay, 5 s and session clip %) and click-through HUD bar.
   - Outlier-filtered amplitude histogram (sample gate, 4-trigger impact detector with pre/post exclusion via delayed commit buffer, Hampel kerb-spike filter, exponential forgetting).
   - Auto-Gain advisor (pre-gain and post-gain modes), non-modal Calibration Wizard, and optional semi-automatic hotkey nudger (off by default, safe-moment gated, ±30% session cap).

## Safety Architecture

- **Strictly Read-Only Shared Memory:** Opens `Local\acevo_pmf_physics`, `Local\acevo_pmf_graphics`, and `Local\acevo_pmf_static` only via `MemoryMappedFile.OpenExisting(..., Read)` after `AssettoCorsaEVO` is detected running. Never pre-creates mappings.
- **No Game Tampering:** Zero DLL injection, zero process hooks, zero memory writes, zero edits inside the AC EVO install directory.
- **Passive Hardware Reading:** DirectInput devices are opened exclusively in `Background | NonExclusive` mode — EvoCompanion never creates FFB effects or interferes with AC EVO's wheelbase FFB lock. `vJoy` devices are excluded from input listening to prevent feedback loops.
- **Single Gated Output Path:** All output emissions pass through `ActionDispatcher` gates (Master Enable, Kill Switch, Game Live & Fresh, Foreground Window check for keyboard `SendInput`, per-action rate limits) with fail-safe `ReleaseAll()` on exit, crash, module fault, or kill switch.
- **Focus-Safe Overlays:** Overlay windows use `WS_EX_LAYERED | WS_EX_TRANSPARENT | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW`, `ShowActivated=false`, and `Topmost=true`. Edit Layout mode is automatically refused/exited while the game is `Live`.

> **Important:** In-game overlays require Assetto Corsa EVO to run in **Borderless** or **Windowed** display mode.

## Prerequisites

- Windows 10/11 (x64)
- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) (for building from source)
- *(Optional)* [vJoy](https://github.com/BrunnerInnovation/vJoy) if you want virtual gamepad button/axis outputs (place `vJoyInterface.dll` in `lib/vjoy/` before publishing, or install system-wide). Keyboard `SendInput` outputs work out of the box without vJoy.

## Build, Test & Package

```powershell
# Build with warnings-as-errors and run all automated unit + architecture tests
./build.ps1

# Run the 10-virtual-hour soak test across all 3 modules
dotnet test -c Release --filter "Category=Soak"

# Run full build + soak test + publish self-contained single-file zip to artifacts/
./build/publish.ps1
```

## CLI Developer Tools

- **Live Telemetry & Hardware Probe:**
  ```powershell
  dotnet run --project tools/EvoCompanion.Probe                  # Live AC EVO shared memory readout
  dotnet run --project tools/EvoCompanion.Probe -- --inputs      # Live DirectInput & keyboard event monitor
  dotnet run --project tools/EvoCompanion.Probe -- --record trace.jsonl
  dotnet run --project tools/EvoCompanion.Probe -- --test-output key 0x1E
  ```
- **Headless Mock / Replay Host:**
  ```powershell
  dotnet run --project tools/EvoCompanion.DevHost -- --scenario lap --modules tcu,blinker,ffb --fast
  dotnet run --project tools/EvoCompanion.DevHost -- --source replay --file tests/TestData/traces/hotlap.jsonl --modules tcu --fast
  ```

## Configuration & Per-Car Profiles

Settings and per-car profiles are stored as JSON in `%APPDATA%\EvoCompanion\`:
- `settings.json` — global app settings, overlay layout, and global module defaults
- `bindings.json` — logical input and output bindings
- `cars/<carId>.json` — automatic per-car overrides, learned TCU gear ratios, and FFB gain notes

See [docs/LIVE_VALIDATION.md](docs/LIVE_VALIDATION.md) for the complete in-game validation checklist and [ARCHITECTURE.md](ARCHITECTURE.md) for system design and instructions on adding new modules.
