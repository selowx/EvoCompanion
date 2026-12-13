# Live In-Game Validation Checklist (M6–M16)

Use this consolidated checklist to validate EvoCompanion live alongside **Assetto Corsa EVO**.
Items marked `[x]` were verified in live Session A (`Audi RS 6 Avant @ Suzuka`, `MOZA R5 Base`).

---

## M6 — Read-Only AC EVO Telemetry Adapter & Probe
- [x] Start `dotnet run --project tools/EvoCompanion.Probe` **before** launching AC EVO, then launch the game. Confirm AC EVO starts normally, Probe connects on track (`SM State: Connected`, `331 Hz`, `Audi RS 6 Avant @ suzuka`).
- [x] Start Probe **after** AC EVO is running (`SM State: Connected`, `333 Hz`, `Audi RS 6 Avant @ suzuka`).
- [x] Verified `docs/acevo/FIELD_VERIFICATION.md` fields: process name (`AssettoCorsaEVO`), gear raw mapping (`0=R, 1=N, 2+=forward`), steering degrees (`+ = right`), `accG` axis order/signs (`Lat=0/-1, Vert=1/+1` gravity-removed `0.0g` at rest, `Long=2/+1`), `slipRatio[4]`, `finalFF` scale (`1.0`), native indicator telemetry (`Off/Left/Right/Hazard`).
- [x] Recorded live driving trace `tests/TestData/traces/hotlap.jsonl` (428 valid frames).
- [ ] (Optional) Record additional traces `cruise_city.jsonl` and `crash_kerbs.jsonl` via `Probe --record`.

## M7 — Passive Windows Hardware Input Listener
- [x] `Probe --inputs` detected `MOZA R5 Base` (`128 buttons, 8 axes, 1 POV`) passively in `Background | NonExclusive` mode while AC EVO was running.
- [x] Confirm in-game FFB stays 100% active while pressing paddles, wheel buttons, and H-shifter gates in `Probe --inputs` (MOZA R5 FFB confirmed normal; axes and buttons `idx=18`, `idx=34` captured).
- [x] Confirm typing in another window registers keyboard events, while keys injected by `SendInput` (`LLKHF_INJECTED`) are **never** echoed back (verified: 0 self-echo events for injected `0x64`).

## M8 — Output Emitters, High-Res Timer & Kill Switch
- [x] Run `dotnet run --project tools/EvoCompanion.Probe -- --test-output key 0x1E` while AC EVO is focused and confirm the pulse triggers the bound action in game (confirmed live in AC EVO via `0x1B`/`0x1A` shift keys).
- [x] Switch focus to another window and confirm `ActionDispatcher` drops keyboard actions with `Dropped(NotForeground)` (confirmed live in Dashboard `Dropped Actions`).
- [ ] (Optional if using vJoy) Run `Probe --test-output vjoy 1:1`, bind in AC EVO controls menu, and press `Ctrl+C` while a button is held to verify vJoy Monitor shows immediate release.

## M12 — Module A: Automatic Transmission (TCU)
- [x] Paddle car in **Sport** mode: confirm smooth load-based upshifts (including full throttle while turning), braking downshifts, anti-stall in Manual mode, and kickdown overtakes without hunting.
- [x] Press a physical paddle: confirm TCU enters `ManualTemp` immediately, holding Right Paddle ~1.5 s returns immediately to `Auto`, and timer returns to `Auto` after 8 s.
- [x] Confirm kill switch (`core.kill_switch`) immediately pauses all shift emissions, releases held outputs, and displays `KILL SWITCH` indicator on active overlays.
- [ ] (If H-shifter attached) Test **Auto-Yield** (engaging a gate yields to `YieldH`; neutral resumes after 0.3 s) and **PRND** selector mode.
- [ ] (If H-shifter attached) Record in `docs/acevo/FIELD_VERIFICATION.md` whether AC EVO accepts sequential input while an H-shifter is configured.

## M13 — Module B: Auto Turn Indicator (Blinker) Canceller
- [x] Perform a 90° junction turn and unwind: confirm the active Left or Right blinker cancels automatically on unwind.
- [x] Perform a gentle motorway lane change (~10° steering): confirm Comfort mode cancels automatically after 3.0 s above 50 km/h.
- [x] Activate Hazard lights and steer through turns: confirm hazards are **never** touched or cancelled.
- [x] Switch rapidly Left → Right → Left: confirm no spurious cancels occur and no blinker is left stuck on.

## M14 & M15 — Module C: FFB Helpers
- [x] Drive a lap including a kerb slam or wall tap: confirm `ImpactDetector` flags the impact and excludes `[t-0.5s, t+2.0s]` from the clean histogram.
- [x] Confirm the live clipping bar and 5 s clip % match heavy cornering load on the wheel (live green/amber/red bar moves continuously after clock sync fix).
- [ ] In the pit lane (or paused), run the non-modal **FFB Calibration Wizard** to calibrate `stepPctPerPress` and confirm whether `finalFF` is pre-gain or post-gain (update `docs/acevo/FIELD_VERIFICATION.md`).
- [ ] Drive 3 clean laps on a car and verify the Auto-Gain recommendation stabilizes within ±2 %.
- [ ] Enable the semi-automatic nudger in the pit lane and confirm hotkey nudges adjust AC EVO's in-game FFB gain to match the tracked value.

## M16 — Click-Through Overlay System
- [x] Run AC EVO in **Borderless** or **Windowed** display mode.
- [x] Enable `GearWidget`, `IndicatorWidget`, and `ClipBarWidget` in the **Overlays** tab.
- [x] Confirm overlays render smoothly on top of AC EVO, mouse clicks pass straight through, and AC EVO never loses focus.
- [x] Confirm overlay windows do not appear in the Windows Taskbar or `Alt+Tab` switcher.
- [x] Confirm **Edit Layout** mode works over AC EVO and exits cleanly on `ESC` (updated per user preference to allow live alignment over in-game HUD).

## M17 — Packaging & Clean Profile Verification
- [x] Run `build/publish.ps1` and verify `artifacts/EvoCompanion-win-x64.zip` builds cleanly (191 tests + 10h soak passed; single-file win-x64 exe built).
