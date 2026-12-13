namespace EvoCompanion.Core.Util;

public sealed class PiecewiseLinear
{
    private readonly float[] _xs;
    private readonly float[] _ys;

    public PiecewiseLinear(float[] xs, float[] ys)
    {
        ArgumentNullException.ThrowIfNull(xs);
        ArgumentNullException.ThrowIfNull(ys);

        if (xs.Length == 0 || xs.Length != ys.Length)
        {
            throw new ArgumentException("xs and ys must be non-empty and of equal length.");
        }

        for (var i = 1; i < xs.Length; i++)
        {
            if (xs[i] <= xs[i - 1])
            {
                throw new ArgumentException($"xs must be strictly increasing (index {i}: {xs[i]} <= {xs[i - 1]}).", nameof(xs));
            }
        }

        _xs = (float[])xs.Clone();
        _ys = (float[])ys.Clone();
    }

    public float Evaluate(float x)
    {
        if (x <= _xs[0])
        {
            return _ys[0];
        }

        var last = _xs.Length - 1;
        if (x >= _xs[last])
        {
            return _ys[last];
        }

        for (var i = 0; i < last; i++)
        {
            if (x <= _xs[i + 1])
            {
                var t = (x - _xs[i]) / (_xs[i + 1] - _xs[i]);
                return _ys[i] + t * (_ys[i + 1] - _ys[i]);
            }
        }

        return _ys[last];
    }
}
