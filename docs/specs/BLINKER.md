# Spec — Module B: Auto Turn-Indicator Canceller (`blinker`)

Simulates a mechanical self-cancelling stalk: arm when the wheel turns past a threshold in the signaled direction, cancel when it unwinds back toward center.

## 1. Steering angle (`SteeringAngleProvider`)
`θ` in degrees, + = right. Source priority (setting `steerSource = Auto|Telemetry|Hardware`):
1. **Telemetry:** `Frame.SteerDegrees` if not null; else `SteerNormalized × lockDeg/2`, where `lockDeg` = car profile `blinker.steerLockDeg` → `SessionInfo.SteerLockDeg`.
2. **Hardware:** logical axis `blinker.steer_axis` (normalized −1..1) × `wheelRotationDeg/2` (global setting, e.g. 900).
3. If neither is available → module goes `Inactive` (diagnostics shows the reason). It never emits.

Signed progress for direction d: `s = θ` for Right, `s = −θ` for Left.

**Threshold scaling** (setting `scaleWithLock`, default on): `θarm = armDeg × lockDeg/900`, `θret = returnDeg × lockDeg/900`. Clamp `θarm ≥ 20°` and `θret ≤ θarm − 10°`.
Defaults: `armDeg = 50`, `returnDeg = 18`, `armDwell = 0.10 s`.

## 2. Indicator state tracking (`IndicatorTracker`)
- **Authoritative source:** `Frame.Indicators` when not null and `IsFresh` (`trackingSource = Telemetry`).
- **Fallback shadow model** (`trackingSource = Shadow`), built from logical inputs `blinker.left`, `blinker.right`, `blinker.hazard` (user's physical buttons, debounced 50 ms). The game binding semantics are **toggle** (setting):

| Shadow state | press Left | press Right | press Hazard |
|---|---|---|---|
| Off | Left | Right | Hazard |
| Left | Off | Right | Hazard |
| Right | Left | Off | Hazard |
| Hazard | Hazard (setting `hazardBlocksLR`) | Hazard | Off |

- Our own emitted cancels update the shadow immediately (injected keys are not seen by the hook, per S6, and vJoy is excluded from listening, per S4).
- Input `blinker.resync` forces shadow = Off. If telemetry becomes available, the shadow is overwritten from telemetry every tick.

## 3. State machine (`BlinkerStateMachine`)
States: `Off`, `Pending(d)`, `Armed(d)`, `Cancelling(d)`, `Hazard`, `Cooldown`, `Inactive`.

| From | Condition | To / Action |
|---|---|---|
| any | tracked = Hazard | **Hazard** (never emits) |
| Hazard | tracked ≠ Hazard | re-evaluate from tracked state (Off/Pending) |
| Off | tracked = d ∈ {L,R} | **Pending(d)**, `tOn = now` |
| Pending(d) / Armed(d) | tracked = opposite d' | **Pending(d')** (clean reset, no emit) |
| Pending(d) / Armed(d) | tracked = Off (user cancelled) | **Off** |
| Pending(d) | `s ≥ θarm` continuously for `armDwell` | **Armed(d)** |
| Pending(d) | comfort mode on AND speed ≥ `comfortMinSpeed` (50 km/h) AND `now − tOn ≥ comfortDuration` (3.0 s) AND never armed | emit cancel → **Cancelling(d)** |
| Armed(d) | `s ≤ θret` | emit cancel → **Cancelling(d)** |
| Cancelling(d) | tracked = Off | **Cooldown** (`cooldown = 0.35 s`) |
| Cancelling(d) | Telemetry source AND still d after `confirmTimeout` (0.6 s) AND telemetry fresh AND `retries < 1` | emit cancel again, `retries++` |
| Cancelling(d) | Shadow source | shadow already Off → **Cooldown** (never retry: a blind retry could re-enable a toggle) |
| Cancelling(d) | retry exhausted | **Off** + `Notify(Warn, "cancel not confirmed")` |
| Cooldown | elapsed | **Off** → re-evaluate. During cooldown only Hazard transitions apply |
| any | game not Live/fresh or no steering source | **Inactive** (no emits). Exit → **Off** |

**Cancel emission:** action `blinker.cancel_left` / `blinker.cancel_right` (Pulse, 60 ms). In toggle mode these are bound to the **same** key/vJoy button as the game's left/right indicator. If the game has a dedicated "indicators off" binding, the user can bind both cancel actions to it instead.

## 4. Safety invariants (must be unit-tested)
1. Never emits while Hazard is active, or within `cooldown` of a previous emit.
2. At most 1 emit per indicator activation in Shadow mode, at most 2 in Telemetry mode.
3. Never emits in Pending unless comfort mode conditions hold.
4. Never emits when the steering source is unavailable.
5. A direction switch never emits.

## 5. Declared inputs/actions & settings
Inputs: `blinker.left`, `blinker.right`, `blinker.hazard`, `blinker.resync`, `blinker.steer_axis` (Axis).
Actions: `blinker.cancel_left`, `blinker.cancel_right`.
Settings: `armDeg, returnDeg, armDwell, scaleWithLock, steerSource, wheelRotationDeg (global), steerLockDeg (car), trackingSource (Auto|Telemetry|Shadow), comfortEnabled, comfortDuration, comfortMinSpeed, cooldown, confirmTimeout, hazardBlocksLR`.
Diagnostics: state, direction, θ, s, θarm, θret, tracking source, last emit time, emit count.
