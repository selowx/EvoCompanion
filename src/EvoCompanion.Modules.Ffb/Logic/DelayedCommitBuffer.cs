namespace EvoCompanion.Modules.Ffb.Logic;

public sealed class DelayedCommitBuffer
{
    private readonly Queue<(double Time, float Amp)> _pending = new(512);

    public long CommittedCount { get; private set; }
    public long ImpactRejectedCount { get; private set; }
    public int PendingCount => _pending.Count;

    public void Push(
        double timestamp,
        float amplitude,
        double delaySec,
        ImpactDetector impactDetector,
        Action<double, float> onCommit)
    {
        _pending.Enqueue((timestamp, amplitude));
        DrainReady(timestamp, delaySec, impactDetector, onCommit);
    }

    public void DrainReady(
        double now,
        double delaySec,
        ImpactDetector impactDetector,
        Action<double, float> onCommit)
    {
        while (_pending.Count > 0 && now - _pending.Peek().Time >= delaySec)
        {
            var item = _pending.Dequeue();
            if (impactDetector.IsExcluded(item.Time))
            {
                ImpactRejectedCount++;
            }
            else
            {
                CommittedCount++;
                onCommit(item.Time, item.Amp);
            }
        }
    }

    public void Reset()
    {
        _pending.Clear();
        CommittedCount = 0;
        ImpactRejectedCount = 0;
    }
}
