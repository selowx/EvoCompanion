using EvoCompanion.Core.Util;
using Microsoft.Extensions.Logging;

namespace EvoCompanion.Modules.Tcu.Logic;

public sealed class ShiftCurves
{
    public const float MinGap = 0.12f;
    public static readonly float[] Breakpoints = [0.0f, 0.25f, 0.50f, 0.75f, 1.0f];

    private readonly PiecewiseLinear _upshift;
    private readonly PiecewiseLinear _downshift;

    public ShiftCurves(float[] upshiftY, float[] downshiftY, ILogger? logger = null)
    {
        ArgumentNullException.ThrowIfNull(upshiftY);
        ArgumentNullException.ThrowIfNull(downshiftY);

        if (upshiftY.Length != Breakpoints.Length || downshiftY.Length != Breakpoints.Length)
        {
            throw new ArgumentException($"Shift curves must have {Breakpoints.Length} breakpoints.");
        }

        var u = new float[Breakpoints.Length];
        var d = new float[Breakpoints.Length];
        var clamped = false;

        for (var i = 0; i < Breakpoints.Length; i++)
        {
            u[i] = Math.Clamp(upshiftY[i], 0.15f, 0.99f);
            d[i] = Math.Clamp(downshiftY[i], 0.05f, 0.95f);

            if (u[i] - d[i] < MinGap)
            {
                var fixedD = Math.Max(0.05f, u[i] - MinGap);
                logger?.LogWarning(
                    "TCU shift curve gap at breakpoint {L:F2} too small (U={U:F2}, D={D:F2} < {Gap:F2}); clamping D to {Fixed:F2}.",
                    Breakpoints[i],
                    u[i],
                    d[i],
                    MinGap,
                    fixedD);
                d[i] = fixedD;
                clamped = true;
            }
        }

        WasClamped = clamped;
        _upshift = new PiecewiseLinear(Breakpoints, u);
        _downshift = new PiecewiseLinear(Breakpoints, d);
    }

    public bool WasClamped { get; }

    public float EvaluateUp(float load) => _upshift.Evaluate(load);

    public float EvaluateDown(float load) => _downshift.Evaluate(load);
}
