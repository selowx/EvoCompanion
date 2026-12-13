# Pending Manual (In-Game / Hardware) Checks

These 🎮 acceptance checks were skipped during unattended execution and should be verified in-game before starting Run 2 (M12–M17).

## M6 — AC EVO Read-Only Telemetry Adapter + Probe
- [ ] Start `dotnet run --project tools/EvoCompanion.Probe` **before** launching AC EVO, then launch the game. Confirm AC EVO starts normally, Probe connects on track, and any other telemetry apps (e.g. SimHub) still work.
- [ ] Start Probe **after** AC EVO is already running. Confirm it connects within 1 s.
- [ ] Fill in `docs/acevo/FIELD_VERIFICATION.md` using Probe (struct sizes, steer sign/scale, accG axes, gear raw values, finalFF scale and pre/post-gain, wheel-slip magnitudes, indicator fields, physics packet rate) and update `AcEvoAdapterOptions` defaults if any differ.
- [ ] Record 3 traces into `tests/TestData/traces/`: `cruise_city.jsonl`, `hotlap.jsonl`, `crash_kerbs.jsonl` via `Probe --record <path>`.
