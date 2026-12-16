# AC EVO field verification (filled in during M6 with `tools/EvoCompanion.Probe`)

Game version: AC EVO (Steam live build)  Date: 2026-12-13  Test car/track: Audi RS 6 Avant @ Suzuka (`MOZA R5 Base`)

| Item | How to test | Result | Adapter option |
|---|---|---|---|
| Game executable name | Task Manager → Details | `AssettoCorsaEVO` (`AssettoCorsaEVO.exe`) | `GameExeNames = ["AssettoCorsaEVO"]` |
| Gear raw values | Select R, N, 1st, 2nd | R=0, N=1, 1st=2, 2nd=3, 3rd=4, 4th=5 (normalized `-1..4` confirmed) | `raw - 1` confirmed |
| Steering sign & scale | Turn wheel full right | `SteerNormalized = +0.982`, `SteerDegrees = +402°` (`+ = right`, RS6 lock ~820°) | `SteerSign = +1`, `SteerIsNormalized = true`, `UseGraphicsSteerDegrees = true` |
| Car steering lock exposed? | Look for a static field | No static lock field, but `SPageFileGraphicEvo.steer_degrees` provides live degrees directly | `UseGraphicsSteerDegrees = true` |
| accG axis order/sign | Right-hand corner, then hard braking & accel | `accG[0]` = LatG (**neg** on right turn → sign `-1`); `accG[1]` = VertG (gravity-removed, `0.0` at rest, sign `+1`); `accG[2]` = LongG (`+1.1 g` accel, `-1.28 g` braking → sign `+1`) | `AccGMap(LatIndex: 0, LatSign: -1, LongIndex: 2, LongSign: +1, VertIndex: 1, VertSign: +1)` |
| finalFF scale | Heavy corner until wheel clips | `[-0.740 .. +0.904]` (normalized ~`[-1, +1]`) | `FfbScale = 1.0` |
| finalFF pre/post gain | Steady corner, change in-game FFB gain −20 % | Pending check in M15 (default assumes post-gain) | `signalIsPostGain` |
| In-game FFB hotkey step | Press FFB + 5× | Pending calibration in M15 wizard | FFB wizard default |
| Wheel slip units | Normal driving vs launch | `wheelSlip[4]` is unnormalized (`0.14..234+`); use `slipRatio[4]` for dimensionless longitudinal slip | `UseSlipRatio = true` |
| Indicator state exposed? | Toggle L/R/Hazard | **YES** — `Off`, `Left`, `Right`, `Hazard` all confirmed live via `SPageFileGraphicEvo.instrumentation` | `IndicatorFieldsAvailable = true` |
| Sequential input accepted with H-shifter configured? (M12) | | Pending M12 check (no H-shifter connected on current rig; MOZA R5 Base detected) | TCU matrix §11 |
| Physics packet rate | Probe packet rate | **333 Hz** | `PollHz = 333` |
| Car drive / performance mode exposed? | Read `performance_mode_name` & `electronics.active_performance_mode` | **YES** — confirmed live (`"RS2"`, `idx=0`, `min=0..max=1`, `modifiable=1` on Audi RS 6 Avant) | `TcuSettings.SyncWithGameDriveMode = true` |
| LocalVelocity axis order | Read `localVelocity[3]` at 21.0 km/h (5.83 m/s) | **YES** — `[0]` = X lateral (`0.074`), `[1]` = Y vertical (`0.070`), `[2]` = Z forward (`5.766 m/s`) | `BodySlipDeg = atan2(v[0], v[2]) * 180/pi` |
