# Spec — Module A: TCU Autoshifter (`tcu`)

All gears normalized: `-1 R, 0 N, 1..Gmax`. `r = rpm / MaxRpm`. Every number below is a **default** in `TcuSettings`, overridable per mode and per car.

## 1. Signal conditioning (`SignalConditioner`)
| Signal | Definition |
|---|---|
| `Tf` (load `L`) | EMA of throttle, τ = 0.15 s, `α = 1 − e^(−dt/τ)` |
| `Ṫ` | `(T(t) − T(t−0.10 s)) / 0.10`, from a 0.25 s ring buffer of raw throttle |
| `ṙpm` | `(rpm(t) − rpm(t−0.05 s)) / 0.05` |
| `cornering` | speed > 30 km/h AND (`|LatG| ≥ 0.35` OR `|SteerDeg| ≥ 25°`). Release at `|LatG| < 0.25` AND `|SteerDeg| < 18°` (hysteresis) |
| `braking` | `Brake ≥ 0.10` |

## 2. Gear-ratio learner (`GearRatioLearner`)
- `K_g = rpm / SpeedKmh` (rpm per km/h) for each forward gear.
- **Learn sample when:** `g ≥ 1`, speed > 15, clutch < 0.05, slip inactive, ≥ 0.5 s since last gear change, `|ṙpm| < 1500`.
- `K_g` = EMA (τ = 1 s). **Valid** after ≥ 1.0 s of samples with coefficient of variation < 3 %. Persist valid ratios to the car profile (`tcu.learnedRatios`). Load them on session start.
- **Fallback projection** when `K_{g±1}` is unknown: `K_{g+1} = K_g·ρ`, `K_{g−1} = K_g/ρ`, ρ = 0.78. If `K_g` is unknown too: `rpm_up = rpm·ρ`, `rpm_dn = rpm/ρ`.
- `r_proj(g') = K_{g'} · SpeedKmh / MaxRpm`. Car speed is used, so the projection is immune to wheelspin.
- **Gmax:** use `SessionInfo.MaxGear` if present. Otherwise learn it: an upshift pulse confirmed to fail twice at gear g sets `Gmax = g`.

## 3. Shift curves (`ShiftCurves`, `PiecewiseLinear` on `L` at breakpoints 0, .25, .5, .75, 1)
| Mode | Upshift `U(L)` in r | Downshift `D(L)` in r |
|---|---|---|
| Comfort/Eco | .30 .36 .48 .65 .88 | .18 .22 .30 .40 .55 |
| Sport | .40 .50 .65 .82 .95 | .25 .32 .42 .55 .70 |
| Track | .60 .70 .82 .92 .97 | .40 .48 .58 .68 .78 |

Settings validation: `U(L) − D(L) ≥ 0.12` at every breakpoint. Otherwise clamp `D` down and log a warning.

## 4. Per-mode timing & limits
| Param | Comfort | Sport | Track |
|---|---|---|---|
| `dwellUp` / `dwellDown` (s) | .25 / .30 | .12 / .15 | .05 / .08 |
| `cooldownUp` / `cooldownDown` (s) | 1.0 / .8 | .6 / .5 | .35 / .3 |
| `lockDownAfterUp` (s) | 2.0 | 1.2 | .6 |
| `liftHold` (s) | 1.0 | 2.0 | 3.0 |
| `rBrake` (braking-downshift target) | .55 | .72 | .85 |
| `rKickdown` / `maxSkip` | .80 / 2 | .88 / 2 | .92 / 3 |
Global: `H_up = H_dn = 0.06`, `rOverRev = 0.95`, `rLimiter = 0.985`, `cooldownBrake = 0.25 s`, `vStop = 8 km/h`.

## 5. Decision rules (`ShiftPlanner`, evaluated every tick in `Auto` state, first match wins)
Let `r_eff = slip ? K_g·Speed/MaxRpm : r` (§6).
1. **Pending shift** in executor → no new decision.
2. **Limiter guard:** `r ≥ rLimiter` for ≥ 0.15 s, `g < Gmax`, not drift-hold, ≥ 0.2 s since last shift → **UP**. Overrides all holds.
3. **Low-speed / stop:** speed < `vStop` AND `g > 1` → **DOWN** (repeat with cooldown 0.2 s until g = 1). Never auto-select N.
4. **Kickdown** (§7) → **DOWN×k**.
5. **Braking downshift:** `braking` AND `LongG < −0.15` AND `g > 1` AND `r_proj(g−1) ≤ min(rBrake, rOverRev)` AND ≥ `cooldownBrake` since last shift AND NOT (`AbsActive` OR rear slip locking) → **DOWN**. If ABS/locking: defer, unless `r < D(0)` (stall guard).
6. **Upshift:** `g < Gmax` AND `r_eff ≥ U(L)` AND `r_proj(g+1) ≥ D(L) + H_up` AND not braking AND no hold (§6) AND ≥ `cooldownUp` since last shift AND the condition has persisted for `dwellUp` → **UP**.
7. **Downshift:** `g > 1` AND `r ≤ D(L)` AND `r_proj(g−1) ≤ min(U(L) − H_dn, rOverRev)` AND ≥ `cooldownDown` since last shift AND ≥ `lockDownAfterUp` since last *up*shift AND persisted `dwellDown`. If `cornering`, it additionally requires `r ≤ D(L) − 0.05` → **DOWN**.

The two projection checks (rules 6 and 7) are the **hysteresis band**: a shift is only taken if it cannot land inside the opposite curve's trigger zone. Dwell, cooldown and `lockDownAfterUp` are the **anti-hunting timers**.

## 6. Holds (`DrivingHolds`) — they block upshifts only
- **Cornering hold:** while `cornering`, plus 0.6 s after release.
- **Lift-off (fast-off) hold:** triggered when `Ṫ ≤ −3.0 /s` with throttle 0.1 s earlier `≥ 0.5`. Lasts `liftHold`, or ends early when throttle `> 0.3` for 0.3 s and not cornering. This prevents the classic naive-autoshifter bug: lifting makes `L` drop, `U(L)` drops, and the box upshifts mid-corner.
- **Slip hold (`SlipDetector`):** active if `rpm / (K_g·Speed) − 1 > 0.10` (only when `K_g` is valid), OR max driven-wheel slip > `slipThreshold` (VERIFY units, default 0.15), OR `ṙpm > 6000` with speed > 10. Release when ratio < 0.05 for 0.3 s. While active, decisions use `r_eff`. **Drift mode** (setting, off by default): slip AND `|LatG| > 0.5` → full gear hold, and the limiter guard is disabled.
- **Braking:** no upshift while `braking`.

## 7. Kickdown (`KickdownDetector`)
- **Trigger:** (`Ṫ ≥ 2.5 /s` AND `T ≥ 0.70`) OR (`T ≥ 0.95` AND `Tf` 0.1 s ago `< 0.80`). Re-arms when `T < 0.6`.
- **Target:** for k = maxSkip…1, pick the largest k with `g − k ≥ 1` AND `r_proj(g−k) ≤ rKickdown`. If none qualifies, no shift (money-shift protection).
- Bypasses dwell and `lockDownAfterUp`. Minimum 0.15 s since last shift.

## 8. Selector & standing start (selector: `R, N, D, S, T, M`; D/S/T = Comfort/Sport/Track)
- **D/S/T** with gear 0 and speed < 3 → UP to 1. With gear −1, speed < 3 and brake ≥ 0.2 → UP×2 (confirmed one at a time).
- **R:** only if speed < 3 AND brake ≥ 0.2 → DOWN until −1. Otherwise ignore and `Notify(Warn)`.
- **N:** shift to 0 (from 1 → DOWN, from −1 → UP).
- **M:** equals `ManualLocked` (§10).

## 9. Shift executor (`ShiftExecutor`)
- **Sequential output** (default): actions `tcu.shift_up` / `tcu.shift_down`, pulse `pulseMs` = 40 (20–120). After each pulse, wait for `Frame.Gear == expected` within `confirmTimeout` = 0.5 s. Multi-step shifts send the next pulse `interPulse` = 0.06 s after confirmation.
  - On timeout: abort the sequence. Two consecutive failed UPs at the same gear set `Gmax`. Otherwise suspend for 2 s and notify.
- **Direct-slot output** (H-pattern via vJoy, opt-in): actions `tcu.slot_R`, `tcu.slot_1`…`tcu.slot_8` declared as `Hold`. Selecting slot g releases the previous slot and holds the new one. Neutral = all released. Assumes AC EVO auto-clutch is enabled.
- **Experimental (off by default, M9b):** virtual clutch (`tcu.clutch_axis` press → 80 ms → slot change → 60 ms → release over 120 ms) and throttle blip both need physical-pedal **passthrough** to vJoy axes. The UI must warn about added latency. Recommend in-game auto-clutch and auto-blip instead.
- The executor exposes `PendingUntil` and `ExpectedGear` for override detection.

## 10. Override state machine (`OverrideStateMachine`)
States: `Suspended`, `Auto`, `ManualTemp`, `ManualLocked`, `YieldH`.

| From | Event | To | Notes |
|---|---|---|---|
| any | game not `Live`/not fresh, or `InPit` (setting) | Suspended | executor aborts, `ReleaseAll` |
| Suspended | Live & fresh | previous active state | |
| Auto | `tcu.paddle_up/down` pressed | ManualTemp | game performs the shift itself; timer = `manualTimeout` (8 s) |
| Auto | gear changed AND no executor pending within 0.5 s | ManualTemp | catches unbound paddles/keyboard |
| ManualTemp | paddle pressed | ManualTemp | timer reset |
| ManualTemp | timer expired AND not cornering AND not braking | Auto | |
| Auto/ManualTemp | `tcu.manual_toggle` | ManualLocked | |
| ManualLocked | `tcu.manual_toggle` | Auto | |
| Auto/ManualTemp/ManualLocked | H-gate held (Auto-Yield mode) | YieldH | |
| YieldH | all gates released ≥ 0.3 s | Auto (or stay, if `yieldResume = Toggle`) | |
| any active | `tcu.mode_cycle` / selector input | same | changes mode/selector only |

Auto shifts are emitted **only** in `Auto`.

## 11. Hardware interaction matrix
| Rig setup | Game bindings | TCU output | Behavior |
|---|---|---|---|
| Paddles only | Paddles → game shift up/down. vJoy button or key → **also** shift up/down | Sequential | Paddle → ManualTemp. Auto resumes after timeout |
| Paddles + H-shifter, **Auto-Yield** (sequential car or game accepts sequential while H configured) | H gates + paddles bound in game | Sequential | Gate engaged → YieldH. Neutral → Auto |
| Paddles + H-shifter, **Auto-Yield, robust path** (H-pattern car in game H mode) | Physical gates **NOT** bound in game. Game gear slots bound to vJoy buttons | Direct-slot + gate **passthrough** | Yield: physical gate mirrored to vJoy slot via fast path. Auto: TCU drives the slots |
| H-shifter as **PRND** | Physical gates **NOT** bound in game | Sequential or direct-slot | Gates map to selector (default: R-gate→R, 1→D, 2→S, 3→T, 4→M, neutral→hold last) |
| Keyboard only | keys | Sequential (SendInput) | requires game focus (gate) |

The UI must show a **binding-conflict warning** when PRND or passthrough mode is active and the user reports that gates are bound in game (checkbox in setup wizard). VERIFY in M9 live test: does AC EVO accept sequential input while an H-shifter is configured?

## 12. Declared inputs/actions
Inputs: `tcu.paddle_up`, `tcu.paddle_down`, `tcu.manual_toggle`, `tcu.mode_cycle`, `tcu.gate_R`, `tcu.gate_1`…`tcu.gate_7`.
Actions: `tcu.shift_up`, `tcu.shift_down` (Pulse); `tcu.slot_R`, `tcu.slot_1`…`tcu.slot_8` (Hold); `tcu.clutch_axis` (Axis, experimental).

## 13. Diagnostics snapshot (`TcuDiagnostics`)
State, mode, selector, gear, expected gear, r, `r_eff`, L, `U(L)`, `D(L)`, `r_proj` up/down, active holds (flags), learned K per gear plus validity, last decision + reason string (formatted on UI side from an enum), shift count, last-shift timestamp.
