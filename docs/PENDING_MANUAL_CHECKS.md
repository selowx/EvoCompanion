# Pending Manual (In-Game / Hardware) Checks

Synced with `docs/LIVE_VALIDATION.md` after live AC EVO validation (`Audi RS 6 Avant @ Suzuka`, `MOZA R5 Base`).

## Completed Live Checks
- [x] **M6:** Pre-launch & post-launch read-only shared memory (`SM State: Connected`, `331–333 Hz`), `FIELD_VERIFICATION.md` completed, `hotlap.jsonl` recorded.
- [x] **M7:** Passive DirectInput on `MOZA R5 Base` with normal live FFB intact; keyboard `LLKHF_INJECTED` verified (`0` self-echo events).
- [x] **M8:** Keyboard `SendInput` shifts confirmed in AC EVO (`0x1B`/`0x1A`); `Dropped(NotForeground)` gate confirmed when unfocused.
- [x] **M11–M12:** TCU Sport/Comfort/Track shifts, full-throttle turning redline guard, manual paddle override, 1.5 s right-paddle hold to Auto, Neutral→1st Auto resume, manual anti-stall, AC EVO Drive Mode auto-sync (`RS2`), Adaptive Mode, and Kill Switch (with overlay badge).
- [x] **M13:** Blinker turn auto-cancel, Comfort lane-change auto-cancel, Hazard protection, and rapid L→R switching.
- [x] **M14:** Live FFB clipping meter (clock-synced) and kerb/wall impact detection & exclusion (coalesced per hit).
- [x] **M16:** Click-through overlays on Borderless AC EVO, zero focus steal, no Taskbar/Alt-Tab entries, 20 px multi-edge + center snap grid, global `ESC` exit, and clean `OnMainWindowClose` exit/reopen.
- [x] **M17:** `./build/publish.ps1` green (199 unit/architecture tests + 10h soak test + `artifacts/EvoCompanion-win-x64.zip`).

## Remaining Optional Checks
- [ ] **M15 (Optional, when FFB +/- keys are bound in AC EVO):** Run the FFB Calibration Wizard in the pit lane to calibrate `stepPctPerPress`, confirm `signalIsPostGain`, verify 3-lap Auto-Gain stability (±2 %), and test semi-automatic nudging.
- [ ] **M6 (Optional):** Record additional traces `cruise_city.jsonl` and `crash_kerbs.jsonl` via `Probe --record`.
- [ ] **M8 (Optional — only if installing vJoy):** Verify `Probe --test-output vjoy 1:1` and Ctrl+C release in vJoy Monitor.
- [ ] **M12 (Optional — only if H-shifter attached):** Verify Auto-Yield and PRND selector modes and document sequential + H-shifter coexistence in `docs/acevo/FIELD_VERIFICATION.md`.
