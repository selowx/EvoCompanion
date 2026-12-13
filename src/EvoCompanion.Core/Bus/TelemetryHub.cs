using EvoCompanion.Core.Telemetry;

namespace EvoCompanion.Core.Bus;

public sealed class TelemetryHub
{
    public const int DefaultHighRateCapacity = 4096;

    private TelemetryFrame _latest = TelemetryFrame.Empty;
    private SessionInfo? _currentSession;
    private readonly SpscRing<HighRateSample> _highRateRing;

    public TelemetryHub(int highRateCapacity = DefaultHighRateCapacity)
    {
        _highRateRing = new SpscRing<HighRateSample>(highRateCapacity);
    }

    public TelemetryFrame Latest => Volatile.Read(ref _latest);

    public SessionInfo? CurrentSession => Volatile.Read(ref _currentSession);

    public long HighRateOverflowCount => _highRateRing.OverflowCount;

    public event Action<SessionInfo>? SessionChanged;

    public void Publish(TelemetryFrame frame)
    {
        ArgumentNullException.ThrowIfNull(frame);
        Volatile.Write(ref _latest, frame);
    }

    public void PublishSession(SessionInfo session)
    {
        ArgumentNullException.ThrowIfNull(session);
        Volatile.Write(ref _currentSession, session);
        SessionChanged?.Invoke(session);
    }

    public bool PushHighRate(in HighRateSample sample)
    {
        return _highRateRing.TryWrite(in sample);
    }

    public int DrainHighRate(List<HighRateSample> destination)
    {
        return _highRateRing.DrainTo(destination);
    }
}
