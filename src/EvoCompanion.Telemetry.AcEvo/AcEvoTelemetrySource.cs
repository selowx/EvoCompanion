using System.Diagnostics;
using EvoCompanion.Core.Bus;
using EvoCompanion.Core.Telemetry;
using EvoCompanion.Core.Timing;
using EvoCompanion.Telemetry.AcEvo.Interop;
using Microsoft.Extensions.Logging;

namespace EvoCompanion.Telemetry.AcEvo;

public sealed class AcEvoTelemetrySource : ITelemetrySource
{
    private const double GraphicsIntervalSeconds = 1.0 / 60.0;
    private const double StaticCheckIntervalSeconds = 1.0;
    private const double OpenRetryIntervalSeconds = 1.0;

    private readonly AcEvoAdapterOptions _options;
    private readonly GameProcessWatcher _processWatcher;
    private readonly SharedMemoryReader _reader;
    private readonly ITickTimer? _timer;
    private readonly IClock? _clock;
    private readonly ILogger? _logger;
    private readonly bool _ownsProcessWatcher;

    private long _startTimestamp;
    private AcEvoGraphics _lastGraphics;
    private AcEvoStatic _lastStatic;
    private SessionInfo? _lastSession;
    private string _lastCarRaw = string.Empty;
    private string _lastTrackRaw = string.Empty;
    private double _lastStaticReadTime = double.NegativeInfinity;
    private string _cachedPerformanceModeName = string.Empty;

    public AcEvoTelemetrySource(
        AcEvoAdapterOptions options,
        GameProcessWatcher? processWatcher = null,
        ITickTimer? timer = null,
        ILogger? logger = null,
        IClock? clock = null)
    {
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _ownsProcessWatcher = processWatcher is null;
        _processWatcher = processWatcher ?? new GameProcessWatcher(_options.GameExeNames);
        _reader = new SharedMemoryReader(_options, logger);
        _timer = timer;
        _logger = logger;
        _clock = clock;
    }

    public string Name => "Assetto Corsa EVO";
    public TelemetrySourceState State => _reader.State;
    public string? FaultReason => _reader.FaultReason;
    public GameProcessWatcher ProcessWatcher => _processWatcher;
    public event Action<SessionInfo>? SessionChanged;

    public Task StartAsync(TelemetryHub hub, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(hub);
        return Task.Factory.StartNew(
            () => RunLoop(hub, ct),
            ct,
            TaskCreationOptions.LongRunning,
            TaskScheduler.Default);
    }

    public ValueTask DisposeAsync()
    {
        _reader.Dispose();
        if (_ownsProcessWatcher)
        {
            _processWatcher.Dispose();
        }

        return ValueTask.CompletedTask;
    }

    private void RunLoop(TelemetryHub hub, CancellationToken ct)
    {
        _startTimestamp = Stopwatch.GetTimestamp();
        if (_ownsProcessWatcher)
        {
            _processWatcher.Start();
        }

        var pollHz = Math.Clamp(_options.PollHz, 30.0, 1000.0);
        var interval = TimeSpan.FromSeconds(1.0 / pollHz);
        var lastOpenAttempt = -OpenRetryIntervalSeconds;
        var lastGraphicsRead = -GraphicsIntervalSeconds;
        var lastPacketId = -1;
        var lastPacketChangeTime = -10.0;
        var hasPhysics = false;
        AcEvoPhysics latestPhysics = default;

        try
        {
            while (!ct.IsCancellationRequested)
            {
                var now = _clock is not null
                    ? _clock.Now
                    : Stopwatch.GetElapsedTime(_startTimestamp).TotalSeconds;

                if (!_processWatcher.IsRunning)
                {
                    if (_reader.IsConnected || _reader.State == TelemetrySourceState.Faulted)
                    {
                        _reader.Close();
                        hasPhysics = false;
                        lastPacketId = -1;
                        _lastCarRaw = string.Empty;
                        _lastTrackRaw = string.Empty;
                        _lastStaticReadTime = double.NegativeInfinity;
                        _lastSession = null;
                        hub.Publish(new TelemetryFrame
                        {
                            Timestamp = now,
                            Status = GameStatus.NotRunning,
                            IsFresh = false
                        });
                    }

                    WaitStep(TimeSpan.FromMilliseconds(200), ct);
                    continue;
                }

                if (!_reader.IsConnected)
                {
                    if (_reader.State == TelemetrySourceState.Faulted)
                    {
                        WaitStep(TimeSpan.FromMilliseconds(500), ct);
                        continue;
                    }

                    if (now - lastOpenAttempt >= OpenRetryIntervalSeconds)
                    {
                        lastOpenAttempt = now;
                        if (_reader.TryOpen())
                        {
                            _reader.TryReadGraphics(out _lastGraphics);
                            _reader.TryReadStatic(out _lastStatic);
                            _cachedPerformanceModeName = ReadPerformanceModeName(in _lastGraphics);
                            lastGraphicsRead = now;
                            CheckSessionChange(in latestPhysics, now, forceStaticRead: true, hub);
                        }
                    }

                    WaitStep(TimeSpan.FromMilliseconds(100), ct);
                    continue;
                }

                if (_reader.TryReadPhysics(out var phys))
                {
                    latestPhysics = phys;
                    hasPhysics = true;

                    if (phys.PacketId != lastPacketId)
                    {
                        lastPacketId = phys.PacketId;
                        lastPacketChangeTime = now;

                        var sample = AcEvoFrameMapper.MapHighRateSample(in phys, now, _options);
                        hub.PushHighRate(in sample);
                    }
                }

                if (now - lastGraphicsRead >= GraphicsIntervalSeconds)
                {
                    lastGraphicsRead = now;
                    if (_reader.TryReadGraphics(out var gfx))
                    {
                        _lastGraphics = gfx;
                        _cachedPerformanceModeName = ReadPerformanceModeName(in _lastGraphics);
                        CheckSessionChange(in latestPhysics, now, forceStaticRead: false, hub);
                    }
                }

                if (hasPhysics)
                {
                    var isFresh = (now - lastPacketChangeTime) <= _options.FreshnessTimeoutSeconds;
                    var fallbackMax = _lastSession?.StaticMaxRpm ?? 0f;
                    var frame = AcEvoFrameMapper.MapFrame(
                        in latestPhysics,
                        in _lastGraphics,
                        now,
                        isFresh,
                        fallbackMax,
                        _options,
                        _cachedPerformanceModeName);
                    hub.Publish(frame);
                }

                WaitStep(interval, ct);
            }
        }
        finally
        {
            _reader.Close();
        }
    }

    private unsafe void CheckSessionChange(in AcEvoPhysics physics, double now, bool forceStaticRead, TelemetryHub hub)
    {
        string car;
        fixed (byte* pCar = _lastGraphics.CarModel)
        {
            car = AcEvoConstants.ReadFixedAscii(pCar, 33);
        }

        var carChanged = !string.Equals(car, _lastCarRaw, StringComparison.Ordinal);
        var shouldReadStatic = forceStaticRead ||
            carChanged ||
            double.IsNegativeInfinity(_lastStaticReadTime) ||
            now - _lastStaticReadTime >= StaticCheckIntervalSeconds;

        var track = _lastTrackRaw;
        if (shouldReadStatic)
        {
            _lastStaticReadTime = now;
            if (_reader.TryReadStatic(out var st))
            {
                _lastStatic = st;
                track = AcEvoConstants.ReadFixedAscii(st.Track, 33);
            }
        }

        if (string.IsNullOrEmpty(car) && string.IsNullOrEmpty(track))
        {
            return;
        }

        var trackChanged = !string.Equals(track, _lastTrackRaw, StringComparison.Ordinal);
        var needsInitialMaxRpmFill = _lastSession is { StaticMaxRpm: <= 0f } && physics.CurrentMaxRpm > 0;

        if (carChanged || trackChanged || needsInitialMaxRpmFill)
        {
            _lastCarRaw = car;
            _lastTrackRaw = track;
            var session = AcEvoFrameMapper.MapSession(in physics, in _lastGraphics, in _lastStatic);
            _lastSession = session;
            hub.PublishSession(session);
            SessionChanged?.Invoke(session);
        }
    }

    private static unsafe string ReadPerformanceModeName(in AcEvoGraphics gfx)
    {
        fixed (byte* pMode = gfx.PerformanceModeName)
        {
            return AcEvoConstants.ReadFixedAscii(pMode, 33);
        }
    }

    private void WaitStep(TimeSpan interval, CancellationToken ct)
    {
        if (_timer is not null)
        {
            _timer.WaitNext(interval, ct);
        }
        else
        {
            var ms = Math.Max(1, (int)Math.Round(interval.TotalMilliseconds));
            ct.WaitHandle.WaitOne(ms);
        }
    }
}
