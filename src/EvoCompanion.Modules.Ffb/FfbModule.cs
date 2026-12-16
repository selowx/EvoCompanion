using System.Text.Json.Nodes;
using EvoCompanion.Core.Actions;
using EvoCompanion.Core.Input;
using EvoCompanion.Core.Modules;
using EvoCompanion.Core.Telemetry;
using EvoCompanion.Modules.Ffb.Logic;

namespace EvoCompanion.Modules.Ffb;

public sealed class FfbModule : IModule
{
    public const string ModuleId = "ffb";
    public const string ApplyNowInputId = "ffb.apply_now";
    public const string ResetStatsInputId = "ffb.reset_stats";
    public const string GainUpActionId = "ffb.gain_up";
    public const string GainDownActionId = "ffb.gain_down";

    private readonly ClipMonitor _clipMonitor = new();
    private readonly SampleGate _sampleGate = new();
    private readonly ImpactDetector _impactDetector = new();
    private readonly DelayedCommitBuffer _delayedCommit = new();
    private readonly HampelFilter _hampel = new();
    private readonly RobustHistogram _histogram = new();
    private readonly AutoGainAdvisor _advisor = new();
    private readonly GainNudger _nudger = new();
    private readonly Action<double, float> _commitCallback;
    private readonly Action<double, float> _hampelAcceptedCallback;

    private IModuleContext? _ctx;
    private FfbSettings _settings = new();
    private double _lastAcceptedSampleTime = double.NegativeInfinity;
    private double _lastHistogramSnapshotTime = double.NegativeInfinity;
    private float[] _cachedHistogram60 = new float[60];
    private long _gatedAfterDrivingStarted;
    private float? _lastObservedGameGainPct;
    private long _pendingNudgeRequestId;
    private float _pendingNudgeStepDelta;

    public FfbModule()
    {
        _commitCallback = OnCommittedCandidate;
        _hampelAcceptedCallback = OnHampelAccepted;
    }

    public ModuleDescriptor Descriptor { get; } = new(
        ModuleId,
        "Force Feedback (FFB) Helpers",
        new Version(1, 0, 0),
        "Read-only FFB clipping monitor, outlier-filtered telemetry histogram, and auto-gain assistant.");

    public void Register(IModuleRegistrar r)
    {
        r.RequestHighRateSamples();

        r.DeclareInput(new LogicalInputDef(ApplyNowInputId, "Apply Recommended FFB Gain Now", InputKind.Button));
        r.DeclareInput(new LogicalInputDef(ResetStatsInputId, "Reset FFB Statistics", InputKind.Button));

        r.DeclareAction(new LogicalActionDef(GainUpActionId, "In-Game FFB Gain +", ActionKind.Pulse, 50));
        r.DeclareAction(new LogicalActionDef(GainDownActionId, "In-Game FFB Gain -", ActionKind.Pulse, 50));

        r.DeclareSettings<FfbSettings>(ModuleId);
    }

    public void Start(IModuleContext ctx)
    {
        _ctx = ctx ?? throw new ArgumentNullException(nameof(ctx));
        ReloadSettings(resetSessionGain: true);
    }

    public void OnSettingsChanged()
    {
        ReloadSettings(resetSessionGain: false);
    }

    public void OnSessionChanged(SessionInfo session)
    {
        _lastObservedGameGainPct = null;
        ResetStats();
        ReloadSettings(resetSessionGain: true);
    }

    public void OnTick(in TickContext ctx)
    {
        if (_ctx is null)
        {
            return;
        }

        var applyNowPressed = false;
        for (var i = 0; i < ctx.Inputs.Count; i++)
        {
            var ev = ctx.Inputs[i];
            if (ev.Type != LogicalInputEventType.Pressed)
            {
                continue;
            }

            if (string.Equals(ev.Id, ResetStatsInputId, StringComparison.Ordinal))
            {
                ResetStats();
            }
            else if (string.Equals(ev.Id, ApplyNowInputId, StringComparison.Ordinal))
            {
                applyNowPressed = true;
            }
        }

        var frame = ctx.Frame;
        var isLiveFresh = frame.Status == GameStatus.Live && frame.IsFresh;

        // Reconcile dropped nudge pulses (e.g. KillSwitch, Foreground, Unbound) so CurrentGainPct does not drift
        if (_pendingNudgeRequestId != 0 && ctx.Feedback.Count > 0)
        {
            for (var i = 0; i < ctx.Feedback.Count; i++)
            {
                var fb = ctx.Feedback[i];
                if (fb.RequestId != _pendingNudgeRequestId)
                {
                    continue;
                }

                _pendingNudgeRequestId = 0;
                if (fb.Result == ActionResult.Dropped)
                {
                    _nudger.OnActionDropped(_pendingNudgeStepDelta, _settings);
                }

                _pendingNudgeStepDelta = 0.0f;
                break;
            }
        }

        // Auto-sync live per-car FFB gain from AC EVO shared memory (car_ffb_mupliplier) when available
        if (isLiveFresh &&
            _settings.AutoSyncCarFfbGain &&
            frame.CarFfbMultiplier is { } carFfbMult &&
            _nudger.State != NudgerState.Nudging)
        {
            var liveGainPct = Math.Clamp(carFfbMult * 100.0f, _settings.GainMinPct, _settings.GainMaxPct);
            if (!_lastObservedGameGainPct.HasValue)
            {
                _lastObservedGameGainPct = liveGainPct;
                if (MathF.Abs(liveGainPct - _nudger.CurrentGainPct) >= 0.5f)
                {
                    _nudger.InitializeGain(liveGainPct);
                }
            }
            else if (MathF.Abs(liveGainPct - _lastObservedGameGainPct.Value) >= 0.5f)
            {
                _lastObservedGameGainPct = liveGainPct;
                if (MathF.Abs(liveGainPct - _nudger.CurrentGainPct) >= 0.5f)
                {
                    _nudger.SyncExternalGain(liveGainPct);
                    ResetHistogramPipeline();
                }
            }
        }

        for (var i = 0; i < ctx.HighRate.Count; i++)
        {
            var sample = ctx.HighRate[i];
            if (isLiveFresh)
            {
                _clipMonitor.OnSample(in sample);
            }

            var gateResult = _sampleGate.Evaluate(in frame, in sample, _settings);
            if (gateResult != SampleGateReason.Accepted)
            {
                // Straight-line low-load driving is normal clean driving, not rejected bad telemetry,
                // so do not penalize Auto-Gain confidence for LowLoad samples.
                if (_histogram.SampleCount > 0 && gateResult != SampleGateReason.LowLoad)
                {
                    _gatedAfterDrivingStarted++;
                }

                continue;
            }

            _impactDetector.Process(in sample, _settings);
            var amp = MathF.Abs(sample.FinalFf) * _settings.FfbScale;
            _delayedCommit.Push(
                sample.Timestamp,
                amp,
                _settings.ImpactPreWindowSec,
                _impactDetector,
                _commitCallback);
        }

        if (isLiveFresh)
        {
            _delayedCommit.DrainReady(ctx.Time, _settings.ImpactPreWindowSec, _impactDetector, _commitCallback);
        }

        _clipMonitor.OnTick(in ctx);

        if (_advisor.TryEvaluate(
                ctx.Time,
                _histogram,
                _gatedAfterDrivingStarted,
                _delayedCommit.ImpactRejectedCount,
                _hampel.SpikeRejectedCount,
                _nudger.CurrentGainPct,
                _settings,
                out var newRec) &&
            newRec is not null)
        {
            _nudger.OnRecommendation(newRec);
            PersistCarStats(newRec.CurrentGainPct, newRec.RecommendedGainPct, _histogram.Percentile(0.99), _histogram.ClipFraction(_settings.ClipThreshold));
        }

        var nudgeResult = _nudger.Step(ctx.Time, in frame, _clipMonitor.Instant, applyNowPressed, _settings);
        if (nudgeResult.EmitDirection > 0)
        {
            _pendingNudgeRequestId = _ctx.Actions.Pulse(GainUpActionId, _settings.NudgePulseMs);
            _pendingNudgeStepDelta = _settings.StepPctPerPress;
        }
        else if (nudgeResult.EmitDirection < 0)
        {
            _pendingNudgeRequestId = _ctx.Actions.Pulse(GainDownActionId, _settings.NudgePulseMs);
            _pendingNudgeStepDelta = -_settings.StepPctPerPress;
        }

        if (nudgeResult.CompletedBatch)
        {
            var lastP99 = _histogram.Percentile(0.99);
            var lastClip = _histogram.ClipFraction(_settings.ClipThreshold);
            var lastRecGain = _advisor.Latest?.RecommendedGainPct;

            // Reset histogram after applying nudge (old samples are no longer valid at the new gain)
            ResetHistogramPipeline();
            PersistCarStats(nudgeResult.UpdatedGainPct, lastRecGain, lastP99, lastClip);
        }

        if (ctx.Time - _lastHistogramSnapshotTime >= 0.25 || double.IsNegativeInfinity(_lastHistogramSnapshotTime))
        {
            _cachedHistogram60 = _histogram.Downsample60();
            _lastHistogramSnapshotTime = ctx.Time;
        }

        var clipSnap = _clipMonitor.GetSnapshot();
        _ctx.Diagnostics.Publish(new FfbDiagnostics(
            clipSnap.Instant,
            clipSnap.PeakHold,
            clipSnap.ClipFrac5s,
            clipSnap.ClipFracSession,
            _histogram.Percentile(0.50),
            _histogram.Percentile(0.95),
            _histogram.Percentile(0.99),
            _histogram.ClipFraction(_settings.ClipThreshold),
            _cachedHistogram60,
            _histogram.AcceptedSeconds,
            _histogram.SampleCount,
            _sampleGate.TotalRejected,
            _delayedCommit.ImpactRejectedCount,
            _hampel.SpikeRejectedCount,
            _sampleGate.NotLiveCount,
            _sampleGate.StaleCount,
            _sampleGate.InPitCount,
            _sampleGate.LowSpeedCount,
            _impactDetector.ImpactCount,
            _nudger.CurrentGainPct,
            _advisor.Latest,
            _nudger.State.ToString(),
            CanRunCalibrationWizard: frame.Status != GameStatus.Live || frame.InPit,
            GatedLowLoad: _sampleGate.LowLoadCount));
    }

    public void Stop()
    {
        _lastObservedGameGainPct = null;
        ResetStats();
        _ctx = null;
    }

    private void OnCommittedCandidate(double timestamp, float amplitude)
    {
        _hampel.ProcessCentered(timestamp, amplitude, _settings, _hampelAcceptedCallback);
    }

    private void OnHampelAccepted(double timestamp, float amplitude)
    {
        var dt = double.IsNegativeInfinity(_lastAcceptedSampleTime)
            ? 1.0 / 333.0
            : Math.Clamp(timestamp - _lastAcceptedSampleTime, 0.0, 0.25);
        _lastAcceptedSampleTime = timestamp;

        _histogram.Add(amplitude, dt, _settings.HistogramHalfLifeSec);
    }

    private void ReloadSettings(bool resetSessionGain)
    {
        if (_ctx is null)
        {
            return;
        }

        var previousGainPct = _settings.CurrentGainPct;
        _settings = _ctx.Settings.Get<FfbSettings>(ModuleId).Clamp();
        _clipMonitor.Configure(_settings.FfbScale, _settings.ClipThreshold);
        if (resetSessionGain)
        {
            _nudger.InitializeGain(_settings.CurrentGainPct);
        }
        else if (MathF.Abs(_settings.CurrentGainPct - previousGainPct) >= 0.05f)
        {
            _nudger.SyncExternalGain(_settings.CurrentGainPct);
            _advisor.Reset();
        }
    }

    private void PersistCarStats(float currentGainPct, float? recommendedGainPct, float p99, float clipFrac)
    {
        if (_ctx is null)
        {
            return;
        }

        _ctx.SettingsWriter.SetCarValue(ModuleId, "currentGainPct", JsonValue.Create(currentGainPct));
        if (recommendedGainPct.HasValue)
        {
            _ctx.SettingsWriter.SetCarValue(ModuleId, "recommendedGainPct", JsonValue.Create(recommendedGainPct.Value));
        }

        _ctx.SettingsWriter.SetCarValue(ModuleId, "lastP99", JsonValue.Create(p99));
        _ctx.SettingsWriter.SetCarValue(ModuleId, "lastClipFrac", JsonValue.Create(clipFrac));
        _ctx.SettingsWriter.SetCarValue(ModuleId, "updatedUtc", JsonValue.Create(DateTimeOffset.UtcNow.ToString("O")));
    }

    private void ResetHistogramPipeline()
    {
        _impactDetector.Reset();
        _delayedCommit.Reset();
        _hampel.Reset();
        _histogram.Reset();
        _advisor.Reset();
        _lastAcceptedSampleTime = double.NegativeInfinity;
        _lastHistogramSnapshotTime = double.NegativeInfinity;
        _cachedHistogram60 = new float[60];
        _gatedAfterDrivingStarted = 0;
    }

    private void ResetStats()
    {
        _clipMonitor.Reset();
        _sampleGate.Reset();
        ResetHistogramPipeline();
        _nudger.Reset();
        _pendingNudgeRequestId = 0;
        _pendingNudgeStepDelta = 0.0f;
    }
}
