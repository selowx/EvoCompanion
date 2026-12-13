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
    private readonly Action<double, float> _commitCallback;

    private IModuleContext? _ctx;
    private FfbSettings _settings = new();
    private double _lastAcceptedSampleTime = double.NegativeInfinity;
    private double _lastHistogramSnapshotTime = double.NegativeInfinity;
    private float[] _cachedHistogram60 = new float[60];

    public FfbModule()
    {
        _commitCallback = OnCommittedCandidate;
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
        ReloadSettings();
    }

    public void OnSettingsChanged()
    {
        ReloadSettings();
    }

    public void OnSessionChanged(SessionInfo session)
    {
        ResetStats();
        ReloadSettings();
    }

    public void OnTick(in TickContext ctx)
    {
        if (_ctx is null)
        {
            return;
        }

        for (var i = 0; i < ctx.Inputs.Count; i++)
        {
            var ev = ctx.Inputs[i];
            if (ev.Type == LogicalInputEventType.Pressed &&
                string.Equals(ev.Id, ResetStatsInputId, StringComparison.Ordinal))
            {
                ResetStats();
            }
        }

        var frame = ctx.Frame;
        var isLiveFresh = frame.Status == GameStatus.Live && frame.IsFresh;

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
            _settings.CurrentGainPct,
            Recommendation: null,
            NudgerState: "Disabled"));
    }

    public void Stop()
    {
        ResetStats();
        _ctx = null;
    }

    private void OnCommittedCandidate(double timestamp, float amplitude)
    {
        if (!_hampel.Process(timestamp, amplitude, _settings))
        {
            return;
        }

        var dt = double.IsNegativeInfinity(_lastAcceptedSampleTime)
            ? 1.0 / 333.0
            : Math.Clamp(timestamp - _lastAcceptedSampleTime, 0.0, 0.25);
        _lastAcceptedSampleTime = timestamp;

        _histogram.Add(amplitude, dt, _settings.HistogramHalfLifeSec);
    }

    private void ReloadSettings()
    {
        if (_ctx is null)
        {
            return;
        }

        _settings = _ctx.Settings.Get<FfbSettings>(ModuleId).Clamp();
        _clipMonitor.Configure(_settings.FfbScale, _settings.ClipThreshold);
    }

    private void ResetStats()
    {
        _clipMonitor.Reset();
        _sampleGate.Reset();
        _impactDetector.Reset();
        _delayedCommit.Reset();
        _hampel.Reset();
        _histogram.Reset();
        _lastAcceptedSampleTime = double.NegativeInfinity;
        _lastHistogramSnapshotTime = double.NegativeInfinity;
        _cachedHistogram60 = new float[60];
    }
}
