namespace EvoCompanion.Modules.Ffb.Logic;

public sealed class RobustHistogram
{
    public const int BinCount = 240;
    public const float MaxValue = 1.2f;
    public const float BinWidth = MaxValue / BinCount; // 0.005

    private const double RenormalizeThreshold = 1e12;

    private readonly double[] _bins = new double[BinCount];
    private double _weightScale = 1.0;
    private double _totalWeight;

    public double AcceptedSeconds { get; private set; }
    public long SampleCount { get; private set; }

    public void Add(float amplitude, double drivingDt, double halfLifeSec = 120.0)
    {
        if (!float.IsFinite(amplitude))
        {
            return;
        }

        if (drivingDt < 0.0)
        {
            drivingDt = 0.0;
        }

        if (SampleCount > 0 && drivingDt > 0.0 && halfLifeSec > 0.0)
        {
            _weightScale *= Math.Pow(2.0, drivingDt / halfLifeSec);
        }

        var idx = ValueToBin(amplitude);
        _bins[idx] += _weightScale;
        _totalWeight += _weightScale;
        AcceptedSeconds += drivingDt;
        SampleCount++;

        if (_weightScale >= RenormalizeThreshold)
        {
            var inv = 1.0 / _weightScale;
            for (var i = 0; i < BinCount; i++)
            {
                _bins[i] *= inv;
            }

            _totalWeight *= inv;
            _weightScale = 1.0;
        }
    }

    public float Percentile(double p)
    {
        if (_totalWeight <= 0.0)
        {
            return 0.0f;
        }

        p = Math.Clamp(p, 0.0, 1.0);
        var target = p * _totalWeight;
        var cumulative = 0.0;

        for (var i = 0; i < BinCount; i++)
        {
            var w = _bins[i];
            if (w <= 0.0)
            {
                continue;
            }

            var next = cumulative + w;
            if (next >= target)
            {
                var frac = (target - cumulative) / w;
                return (float)((i + Math.Clamp(frac, 0.0, 1.0)) * BinWidth);
            }

            cumulative = next;
        }

        return MaxValue;
    }

    public float ClipFraction(float clipThreshold = 0.95f)
    {
        if (_totalWeight <= 0.0)
        {
            return 0.0f;
        }

        var startBin = ValueToBin(clipThreshold);
        var clippedWeight = 0.0;
        for (var i = startBin; i < BinCount; i++)
        {
            clippedWeight += _bins[i];
        }

        return (float)(clippedWeight / _totalWeight);
    }

    public float[] Downsample60()
    {
        var result = new float[60];
        if (_totalWeight <= 0.0)
        {
            return result;
        }

        var invTotal = 1.0 / _totalWeight;
        for (var i = 0; i < 60; i++)
        {
            var baseBin = i * 4;
            var sum = _bins[baseBin] + _bins[baseBin + 1] + _bins[baseBin + 2] + _bins[baseBin + 3];
            result[i] = (float)(sum * invTotal);
        }

        return result;
    }

    public void Reset()
    {
        Array.Clear(_bins, 0, _bins.Length);
        _weightScale = 1.0;
        _totalWeight = 0.0;
        AcceptedSeconds = 0.0;
        SampleCount = 0;
    }

    private static int ValueToBin(float value)
    {
        if (value <= 0.0f)
        {
            return 0;
        }

        var bin = (int)(value / BinWidth);
        return bin >= BinCount ? BinCount - 1 : bin;
    }
}
