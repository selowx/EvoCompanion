using EvoCompanion.Modules.Tcu.Logic;
using Xunit;

namespace EvoCompanion.Modules.Tcu.Tests;

public sealed class ShiftCurvesTests
{
    [Fact]
    public void Evaluate_ComfortBreakpointsAndMidpoints_MatchesSpec()
    {
        var p = TcuModeProfile.CreateComfort();
        var curves = new ShiftCurves(p.UpshiftRpmRatio, p.DownshiftRpmRatio);

        Assert.False(curves.WasClamped);
        Assert.Equal(0.30f, curves.EvaluateUp(0.0f), 4);
        Assert.Equal(0.36f, curves.EvaluateUp(0.25f), 4);
        Assert.Equal(0.48f, curves.EvaluateUp(0.50f), 4);
        Assert.Equal(0.65f, curves.EvaluateUp(0.75f), 4);
        Assert.Equal(0.88f, curves.EvaluateUp(1.0f), 4);

        // Midpoint L=0.125 between 0.30 and 0.36 -> 0.33
        Assert.Equal(0.33f, curves.EvaluateUp(0.125f), 4);
        // Downshift at L=0.5 -> 0.30
        Assert.Equal(0.30f, curves.EvaluateDown(0.50f), 4);
    }

    [Fact]
    public void Constructor_InvalidGapLessThan012_ClampsDownshiftCurve()
    {
        var curves = new ShiftCurves(
            [0.30f, 0.36f, 0.48f, 0.65f, 0.88f],
            [0.25f, 0.30f, 0.45f, 0.60f, 0.85f]); // gaps < 0.12

        Assert.True(curves.WasClamped);
        Assert.True(curves.EvaluateUp(0.0f) - curves.EvaluateDown(0.0f) >= 0.119f);
        Assert.True(curves.EvaluateUp(0.5f) - curves.EvaluateDown(0.5f) >= 0.119f);
        Assert.True(curves.EvaluateUp(1.0f) - curves.EvaluateDown(1.0f) >= 0.119f);
    }
}
