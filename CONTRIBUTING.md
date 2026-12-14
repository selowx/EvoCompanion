# Contributing to EvoCompanion

Contributions, bug reports, car-specific TCU/FFB tuning feedback, and new modules are welcome!

## Prerequisites
- Windows 10/11 (x64)
- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)

## Building & Testing
Run the full build and test suite before opening a pull request:

```powershell
./build.ps1
```

This runs `dotnet build -c Release -warnaserror` and all automated unit + architecture guardrail tests (`EvoCompanion.Architecture.Tests` enforces read-only shared memory safety and module isolation).

## Architecture & Safety Rules
Please read [ARCHITECTURE.md](ARCHITECTURE.md) and [AGENTS.md](AGENTS.md) before modifying code:
- **Strictly read-only telemetry:** Never pre-create or open AC EVO shared memory maps with write permissions.
- **Passive hardware reading:** DirectInput devices must use `Background | NonExclusive` mode only; never download FFB effects.
- **Module isolation:** Modules live in `src/EvoCompanion.Modules.*`, consume only normalized `TelemetryFrame` / `SessionInfo` / `HighRateSample` via `EvoCompanion.Core`, and emit outputs exclusively through `IActionSink`.
- **Pure logic:** Keep `Logic/` classes deterministic, lock-free, and unit-testable with synthetic frames (`ScenarioBuilder` + `ManualClock`).
