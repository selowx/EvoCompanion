namespace EvoCompanion.Core.Util;

public sealed class Ema
{
    private readonly double _tau;

    public Ema(double tau)
    {
        if (tau <= 0 || double.IsNaN(tau) || double.IsInfinity(tau))
        {
            throw new ArgumentOutOfRangeException(nameof(tau), "Time constant tau must be positive and finite.");
        }

        _tau = tau;
    }

    public double Value { get; private set; }
    public bool IsInitialized { get; private set; }

    public double Update(double x, double dt)
    {
        if (!IsInitialized)
        {
            Value = x;
            IsInitialized = true;
            return Value;
        }

        if (dt <= 0.0)
        {
            return Value;
        }

        var alpha = 1.0 - Math.Exp(-dt / _tau);
        Value += alpha * (x - Value);
        return Value;
    }

    public void Reset()
    {
        Value = 0.0;
        IsInitialized = false;
    }
}
