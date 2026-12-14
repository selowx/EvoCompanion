namespace EvoCompanion.Modules.Ffb.Logic;

public sealed class HampelFilter
{
    private const float MadScale = 1.4826f;

    private readonly Queue<(double Time, float Amp)> _window = new(160);
    private readonly Queue<(double Time, float Amp)> _centeredHistory = new(160);
    private readonly Queue<(double Time, float Amp)> _centeredPending = new(96);
    private float[] _valuesScratch = new float[160];
    private float[] _deviationsScratch = new float[160];

    public long AcceptedCount { get; private set; }
    public long SpikeRejectedCount { get; private set; }

    public bool Process(double timestamp, float amplitude, FfbSettings settings)
    {
        var cutoff = timestamp - settings.HampelWindowSec;
        while (_window.Count > 0 && _window.Peek().Time < cutoff)
        {
            _window.Dequeue();
        }

        _window.Enqueue((timestamp, amplitude));

        var n = _window.Count;
        if (n < 3)
        {
            AcceptedCount++;
            return true;
        }

        EnsureScratchCapacity(n);

        var idx = 0;
        foreach (var item in _window)
        {
            _valuesScratch[idx++] = item.Amp;
        }

        Array.Sort(_valuesScratch, 0, n);
        var median = ComputeMedianSorted(_valuesScratch, n);

        for (var i = 0; i < n; i++)
        {
            _deviationsScratch[i] = MathF.Abs(_valuesScratch[i] - median);
        }

        Array.Sort(_deviationsScratch, 0, n);
        var mad = ComputeMedianSorted(_deviationsScratch, n);

        var threshold = MathF.Max(settings.HampelSigmaFactor * MadScale * mad, settings.HampelMinDelta);
        if (amplitude - median > threshold)
        {
            SpikeRejectedCount++;
            return false;
        }

        AcceptedCount++;
        return true;
    }

    /// <summary>
    /// Centered Hampel filter over [t - W/2, t + W/2]. Avoids causal ramp-in rejection on fast corner entries
    /// while rejecting brief isolated kerb spikes surrounded by lower neighbors on both sides.
    /// </summary>
    public void ProcessCentered(
        double timestamp,
        float amplitude,
        FfbSettings settings,
        Action<double, float> onAccepted)
    {
        _centeredHistory.Enqueue((timestamp, amplitude));
        _centeredPending.Enqueue((timestamp, amplitude));

        var halfWindow = settings.HampelWindowSec * 0.5;
        while (_centeredPending.Count > 0 && timestamp - _centeredPending.Peek().Time >= halfWindow)
        {
            var candidate = _centeredPending.Dequeue();
            var lower = candidate.Time - halfWindow;
            var upper = candidate.Time + halfWindow;

            while (_centeredHistory.Count > 0 && _centeredHistory.Peek().Time < lower)
            {
                _centeredHistory.Dequeue();
            }

            EnsureScratchCapacity(_centeredHistory.Count);
            var n = 0;
            foreach (var item in _centeredHistory)
            {
                if (item.Time > upper)
                {
                    break;
                }

                _valuesScratch[n++] = item.Amp;
            }

            if (n < 3)
            {
                AcceptedCount++;
                onAccepted(candidate.Time, candidate.Amp);
                continue;
            }

            Array.Sort(_valuesScratch, 0, n);
            var median = ComputeMedianSorted(_valuesScratch, n);

            for (var i = 0; i < n; i++)
            {
                _deviationsScratch[i] = MathF.Abs(_valuesScratch[i] - median);
            }

            Array.Sort(_deviationsScratch, 0, n);
            var mad = ComputeMedianSorted(_deviationsScratch, n);

            var threshold = MathF.Max(settings.HampelSigmaFactor * MadScale * mad, settings.HampelMinDelta);
            if (candidate.Amp - median > threshold)
            {
                SpikeRejectedCount++;
            }
            else
            {
                AcceptedCount++;
                onAccepted(candidate.Time, candidate.Amp);
            }
        }
    }

    public void Reset()
    {
        _window.Clear();
        _centeredHistory.Clear();
        _centeredPending.Clear();
        AcceptedCount = 0;
        SpikeRejectedCount = 0;
    }

    private void EnsureScratchCapacity(int required)
    {
        if (_valuesScratch.Length < required)
        {
            var next = Math.Max(required, _valuesScratch.Length * 2);
            _valuesScratch = new float[next];
            _deviationsScratch = new float[next];
        }
    }

    private static float ComputeMedianSorted(float[] sorted, int count)
    {
        var mid = count / 2;
        return (count & 1) == 1
            ? sorted[mid]
            : 0.5f * (sorted[mid - 1] + sorted[mid]);
    }
}
