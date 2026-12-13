# Spec — Module C: FFB Helpers (`ffb`)

Read-only analysis of AC EVO's `finalFF` signal. The module **never** touches the wheelbase (S4). Its only output is the optional in-game FFB `+`/`−` hotkey nudge.

## 1. Sampling
- The module calls `RequestHighRateSamples()` and consumes every `HighRateSample` (deduplicated by physics `packetId`, telemetry thread at 250–500 Hz). It does not rely on the 60–120 Hz frame alone, because peaks would be missed.
- `a = |FinalFf| × ffbScale` (`ffbScale` default 1.0, VERIFY). `a = 1.0` is device full scale.
- Setting `signalIsPostGain` (VERIFY in `FIELD_VERIFICATION.md`): whether `finalFF` already includes the in-game gain.

## 2. Real-time clipping monitor (`ClipMonitor`), on all live samples (no outlier filtering)
- `instant` = max `a` over the last 50 ms.
- `peakHold` = max `a`, held 1.5 s, then decays at 0.5 /s.
- `clipFrac5s` and `clipFracSession` = share of samples with `a ≥ clipThreshold` (0.95).
- Color bands for UI/overlay: `< 0.80` green, `0.80–0.95` amber, `≥ 0.95` red.

## 3. Outlier filtering pipeline for auto-gain (per sample, in order)
1. **`SampleGate`:** accept only if `Status == Live`, `IsFresh`, `!InPit`, `SpeedKmh ≥ 20`. Otherwise the sample is discarded (counted as `gated`).
2. **`ImpactDetector`:** flags an impact at time t if any of:
   - `sqrt(LatG² + LongG²) > 3.5 g`
   - jerk `|ΔG|/Δt > 40 g/s` (over a 20 ms window)
   - `|VertG − 1| > 2.5 g` (heavy landing or kerb slam)
   - speed drop > 20 km/h within 0.5 s while `Brake < 0.5` (unbraked deceleration means a crash)
   The exclusion window is `[t − 0.5 s, t + 2.0 s]`.
3. **`DelayedCommitBuffer`:** samples wait 0.5 s before commit, so the *pre-impact* part of the exclusion window can still be dropped. Samples inside any exclusion window are discarded (counted as `impact`).
4. **`HampelFilter`:** on a rolling 250 ms window of committed candidates, drop `a` if `a − median > max(5 · 1.4826 · MAD, 0.15)` (counted as `spike`). This removes isolated kerb or curb spikes.
5. Surviving samples go into **`RobustHistogram`**: 240 bins over [0, 1.2] (bin width 0.005), with exponential forgetting (half-life 120 s of driving time). It provides P50/P95/P99/`clipFrac`.

## 4. Auto-gain advisor (`AutoGainAdvisor`)
Evaluate every 10 s once ≥ 60 s of accepted samples exist. Targets: `clipMax = 0.5 %`, `P99 ∈ [0.88, 0.95]`, `P99target = 0.92`.

**If `signalIsPostGain` (signal saturates at 1.0):**
- `clipFrac > clipMax` → `m = clamp(1 − 4·clipFrac, 0.80, 0.97)`
- else if `P99 < 0.88` → `m = clamp(P99target / P99, 1.00, 1.25)`
- else → `m = 1` (converged)
- `recommendedGain = currentGain · m`

**If pre-gain (unsaturated raw signal; better):** `recommendedGain = clamp(P99target / P99_raw, gainMin, gainMax)`, a direct solution.

Output: `GainRecommendation(currentGain, recommendedGain, m, confidence, acceptedSeconds, rejectedShare by reason)`. `confidence` = `min(1, acceptedSeconds/180) × (1 − rejectedShare)`.

## 5. Semi-automatic nudger (`GainNudger`, off by default)
- **Inputs:** `currentGainPct` (user enters the in-game value once per car; then it is tracked by every nudge), `stepPctPerPress` (calibrated by the user in the wizard: press N times, read the in-game value, divide).
- **Apply condition:** two consecutive recommendations within 2 % of each other, `|delta| ≥ 1 step`, confidence ≥ 0.6, AND a safe moment (`SpeedKmh < 5` OR `InPit` OR the user pressed `ffb.apply_now`). Optional "straight-line" mode: `|LatG| < 0.2` AND `instant < 0.3` for 1 s.
- **Limits:** ≤ 5 presses per application, 150 ms apart (Pulse 50 ms); ≤ ±30 % cumulative change per session; never below `gainMin` (20 %) or above `gainMax` (150 %).
- After applying: update `currentGainPct`, **reset the histogram** (old samples are invalid), and persist to the car profile.
- Actions: `ffb.gain_up`, `ffb.gain_down`, bound by the user to the same keys as AC EVO's FFB hotkeys.

## 6. Per-car profile data
`ffb.currentGainPct`, `ffb.recommendedGainPct`, `ffb.lastP99`, `ffb.lastClipFrac`, `ffb.notes` (free text), `ffb.updatedUtc`.

## 7. Extensibility
`IFfbHelper` (Logic) is the internal extension point: `OnSample(in HighRateSample)`, `OnTick(in TickContext)`, `Snapshot()`. `ClipMonitor` and `AutoGainAdvisor` are the first two helpers. Future steering-lock or wheelbase-vendor helpers go behind an `IWheelbaseAdapter` capability interface in a separate platform project. They must use vendor SDK channels, **never DirectInput FFB**, because AC EVO holds the exclusive FFB device lock.

## 8. Declared inputs/actions
Inputs: `ffb.apply_now`, `ffb.reset_stats`. Actions: `ffb.gain_up`, `ffb.gain_down`.
Diagnostics: instant, peakHold, clip fractions, P50/P95/P99, histogram (downsampled to 60 bins for UI), recommendation, rejected counts, nudger state.
