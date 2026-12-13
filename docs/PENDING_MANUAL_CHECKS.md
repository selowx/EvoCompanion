# Pending Manual (In-Game / Hardware) Checks

These 🎮 acceptance checks were skipped during unattended execution and should be verified in-game before starting Run 2 (M12–M17).

## M6 — AC EVO Read-Only Telemetry Adapter + Probe
- [ ] Start `dotnet run --project tools/EvoCompanion.Probe` **before** launching AC EVO, then launch the game. Confirm AC EVO starts normally, Probe connects on track, and any other telemetry apps (e.g. SimHub) still work.
- [ ] Start Probe **after** AC EVO is already running. Confirm it connects within 1 s.
- [ ] Fill in `docs/acevo/FIELD_VERIFICATION.md` using Probe (struct sizes, steer sign/scale, accG axes, gear raw values, finalFF scale and pre/post-gain, wheel-slip magnitudes, indicator fields, physics packet rate) and update `AcEvoAdapterOptions` defaults if any differ.
- [ ] Record 3 traces into `tests/TestData/traces/`: `cruise_city.jsonl`, `hotlap.jsonl`, `crash_kerbs.jsonl` via `Probe --record <path>`.

## M7 — Windows Hardware Input Listener
- [ ] With AC EVO running and FFB active, run `dotnet run --project tools/EvoCompanion.Probe -- --inputs` and confirm paddle, H-gate, and button-box presses appear while **in-game FFB stays fully working** and paddles still shift in-game.
- [ ] Type in another window and confirm key events appear. Confirm keys injected via `SendInput` (tested in M8) are **not** echoed by the keyboard hook.

## M8 — Output Emitters, High-Res Timer, Kill Switch
- [ ] Run `dotnet run --project tools/EvoCompanion.Probe -- --test-output vjoy 1:1` (after installing vJoy + copying `vJoyInterface.dll` into `lib/vjoy/`) and confirm AC EVO's controls menu detects the pulse and binds it.
- [ ] Run `dotnet run --project tools/EvoCompanion.Probe -- --test-output key 0x1E` while AC EVO is focused and confirm keystroke shifts gear; confirm `ActionDispatcher` drops with `NotForeground` when another window is focused.
- [ ] Stop Probe with Ctrl+C while a vJoy button is held and verify via vJoy Monitor that it releases cleanly.

## M11 — TCU Open-Loop Real-Trace Check
- [ ] Once `tests/TestData/traces/hotlap.jsonl` is recorded in M6, run `dotnet run --project tools/EvoCompanion.DevHost -- --source replay --file tests/TestData/traces/hotlap.jsonl --modules tcu --fast` and confirm braking downshifts and mid-corner holds look plausible.
