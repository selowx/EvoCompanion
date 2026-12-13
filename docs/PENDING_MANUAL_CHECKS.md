# Pending Manual (In-Game / Hardware) Checks

## M6 — AC EVO Read-Only Telemetry Adapter + Probe
- [ ] Start `dotnet run --project tools/EvoCompanion.Probe` **before** launching AC EVO, then launch the game. Confirm AC EVO starts normally, Probe connects on track, and any other telemetry apps (e.g. SimHub) still work.
- [x] Start Probe **after** AC EVO is already running. Confirmed instant connection (`SM State: Connected`, `333 Hz`, `Audi RS 6 Avant @ suzuka`).
- [x] Filled in `docs/acevo/FIELD_VERIFICATION.md` using live Probe capture and updated `AccGAxisMap` (`Lat=0/-1, Long=2/+1, Vert=1/+1`) and `UseSlipRatio = true` defaults.
- [x] Recorded live driving trace `tests/TestData/traces/hotlap.jsonl` (428 valid frames). Optional extra traces (`cruise_city.jsonl`, `crash_kerbs.jsonl`) can be recorded anytime.

## M7 — Windows Hardware Input Listener
- [x] With AC EVO running, `Probe --inputs` passively detected `MOZA R5 Base` (`Buttons=128 Axes=8 POVs=1`) in `Background | NonExclusive` mode.
- [ ] Confirm in-game FFB stays active while pressing paddles/buttons in `Probe --inputs`, and confirm injected keys are not echoed by the keyboard hook.

## M8 — Output Emitters, High-Res Timer, Kill Switch
- [ ] Run `dotnet run --project tools/EvoCompanion.Probe -- --test-output key 0x1E` while AC EVO is focused and confirm keystroke shifts gear; confirm `ActionDispatcher` drops with `NotForeground` when another window is focused.
- [ ] (Optional if installing vJoy) Run `Probe --test-output vjoy 1:1`, bind in AC EVO, and confirm Ctrl+C releases held vJoy buttons cleanly.

## M11 — TCU Open-Loop Real-Trace Check
- [x] Verified `DevHost --source replay --file tests/TestData/traces/hotlap.jsonl --modules tcu --fast` and `GoldenTraceTests` on live AC EVO trace.

## M12 — TCU Override SM, H-Shifter Modes, UI
- [ ] In-game paddle car (Sport): confirm natural upshifts, braking downshifts, and kickdown overtakes.
- [ ] Press physical paddle -> confirm TCU enters `ManualTemp`, and returns to `Auto` after 8 s when not cornering/braking.
- [ ] (If H-shifter attached) Test Auto-Yield and PRND selector modes, and verify in `FIELD_VERIFICATION.md` whether AC EVO accepts sequential input while an H-shifter is configured.

## M13 — Auto Turn Indicator (Blinker) Canceller
- [ ] In-game: a 90° junction turn cancels the active indicator automatically on unwind.
- [ ] In-game: a motorway lane change does not cancel with Comfort off, or cancels after 3 s with Comfort on above 50 km/h.
- [ ] In-game: hazard lights are never cancelled.
- [ ] In-game: rapid Left → Right switching never leaves an indicator stuck on.

## M14 — FFB Clipping Monitor & Outlier Pipeline
- [ ] In-game: drive a lap with a deliberate wall tap / kerb slam and confirm the impact is flagged and excluded from the filtered histogram.
- [ ] In-game: confirm the live clipping bar and clip % match what you feel in high-load corners.

## M15 — FFB Auto-Gain Advisor, Semi-Auto Nudger & Calibration Wizard
- [ ] In-game: run the FFB Calibration Wizard in the pit lane to calibrate `stepPctPerPress` and confirm `signalIsPostGain` in `docs/acevo/FIELD_VERIFICATION.md`.
- [ ] In-game: drive 3 laps on a new car and confirm the gain recommendation stabilizes within ±2 %.
- [ ] In-game: enable the semi-automatic nudger in the pit lane and verify the hotkey nudges update in-game FFB gain to match the app's tracked value.

## M16 — Click-Through Overlay System & Widgets
- [ ] Run AC EVO in Borderless/Windowed mode and enable `GearWidget`, `IndicatorWidget`, and `ClipBarWidget` in the Overlays tab.
- [ ] Confirm mouse clicks pass directly through overlays and AC EVO never loses focus while overlays update at 30 Hz.
- [ ] Confirm overlay windows produce no Taskbar or Alt-Tab entries.
- [ ] Confirm Edit Layout mode is refused (and auto-exits) whenever the game is Live.

## M17 — Packaging & Clean Profile Check
- [ ] Run `./build/publish.ps1` and verify `artifacts/EvoCompanion-win-x64.zip` launches cleanly on a fresh Windows user profile.
- [ ] Full consolidated in-game validation checklist is available in `docs/LIVE_VALIDATION.md`.
