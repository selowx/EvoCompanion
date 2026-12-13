# AC EVO field verification (fill in during M6 with `tools/EvoCompanion.Probe`)

Game version: ______  Date: ______

| Item | How to test | Result | Adapter option |
|---|---|---|---|
| Game executable name | Task Manager → Details | | `GameExeNames` |
| Gear raw values | Select R, N, 1st, 2nd | R=__ N=__ 1=__ | (expect 0/1/2) |
| Steering sign & scale | Turn wheel full right | value=__ (normalized? degrees?) | `SteerSign`, `SteerIsNormalized` |
| Car steering lock exposed? | Look for a static field | yes/no | `SessionInfo.SteerLockDeg` |
| accG axis order/sign | Right-hand corner, then hard braking | lat idx/sign __, long idx/sign __, vert idx __ | `AccGAxisMap` |
| finalFF scale | Heavy corner until wheel clips | max |finalFF| = __ | `FfbScale` |
| finalFF pre/post gain | Steady corner, change in-game FFB gain −20 % | finalFF changed? yes/no | `signalIsPostGain` |
| In-game FFB hotkey step | Press FFB + 5× | Δ gain = __ % | FFB wizard default |
| Wheel slip units | Wheelspin from standstill | typical / spin values __ | `slipThreshold` |
| Indicator state exposed? | Toggle L/R/Hazard | field(s) __ | `IndicatorFieldsAvailable` |
| Sequential input accepted with H-shifter configured? (M12) | | yes/no | TCU matrix §11 |
| Physics packet rate | Probe packet rate | __ Hz | `PollHz` |
