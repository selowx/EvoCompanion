using EvoCompanion.Core.Telemetry;
using EvoCompanion.Modules.Tcu.Logic;
using Xunit;

namespace EvoCompanion.Modules.Tcu.Tests;

public sealed class SelectorTests
{
    private static PlannerInput MakeInput(TelemetryFrame frame, TcuSelector selector, double time = 1.0)
    {
        var settings = new TcuSettings { Mode = TcuMode.Comfort };
        var profile = settings.GetProfile(TcuMode.Comfort);
        var curves = new ShiftCurves(profile.UpshiftRpmRatio, profile.DownshiftRpmRatio);
        return new PlannerInput
        {
            Time = time,
            Dt = 0.01,
            Frame = frame,
            Signals = new ConditionedSignals(0f, 0f, 0f, 0f, 0f, false, frame.Brake >= 0.10f, 0f),
            Settings = settings,
            Profile = profile,
            Curves = curves,
            Learner = new GearRatioLearner(),
            LastShiftTime = -10.0,
            LastUpshiftTime = -10.0,
            MaxGear = 6,
            Selector = selector
        };
    }

    [Fact]
    public void LowSpeedStop_Below8Kmh_DownshiftsTo1stAndNeverSelectsNeutral()
    {
        var planner = new ShiftPlanner();
        var f2 = new TelemetryFrame { Status = GameStatus.Live, IsFresh = true, Gear = 2, SpeedKmh = 5f, Rpm = 900f, MaxRpm = 7500f };
        var d1 = planner.Evaluate(MakeInput(f2, TcuSelector.D));
        Assert.Equal(ShiftDecisionKind.Down, d1.Kind);
        Assert.Equal(ShiftDecisionReason.LowSpeedStop, d1.Reason);

        var f1 = f2 with { Gear = 1, SpeedKmh = 0f };
        var d2 = planner.Evaluate(MakeInput(f1, TcuSelector.D));
        Assert.Equal(ShiftDecisionKind.None, d2.Kind);
    }

    [Fact]
    public void StandingStart_InDrive_ShiftsFromNeutralAndReverseToFirst()
    {
        var planner = new ShiftPlanner();

        // Neutral -> 1st
        var fN = new TelemetryFrame { Status = GameStatus.Live, IsFresh = true, Gear = 0, SpeedKmh = 0f, Rpm = 900f, MaxRpm = 7500f };
        var decN = planner.Evaluate(MakeInput(fN, TcuSelector.D));
        Assert.Equal(ShiftDecisionKind.Up, decN.Kind);
        Assert.Equal(1, decN.Steps);
        Assert.Equal(ShiftDecisionReason.SelectorStandingStart, decN.Reason);

        // Reverse without brake -> blocked
        var fRNoBrake = fN with { Gear = -1, Brake = 0f };
        Assert.Equal(ShiftDecisionKind.None, planner.Evaluate(MakeInput(fRNoBrake, TcuSelector.D)).Kind);

        // Reverse with brake >= 0.2 -> UP x 2
        var fRBrake = fN with { Gear = -1, Brake = 0.5f };
        var decR = planner.Evaluate(MakeInput(fRBrake, TcuSelector.D));
        Assert.Equal(ShiftDecisionKind.Up, decR.Kind);
        Assert.Equal(2, decR.Steps);
    }

    [Fact]
    public void SelectorReverse_RequiresSpeedBelow3AndBrakeAtLeast02()
    {
        var planner = new ShiftPlanner();

        // Too fast -> refused + warning flag
        var fast = new TelemetryFrame { Status = GameStatus.Live, IsFresh = true, Gear = 1, SpeedKmh = 10f, Brake = 0.5f, MaxRpm = 7500f };
        Assert.Equal(ShiftDecisionKind.None, planner.Evaluate(MakeInput(fast, TcuSelector.R)).Kind);
        Assert.True(planner.UnsafeReverseRequested);

        // No brake -> refused + warning flag
        var noBrake = fast with { SpeedKmh = 0f, Brake = 0.05f };
        Assert.Equal(ShiftDecisionKind.None, planner.Evaluate(MakeInput(noBrake, TcuSelector.R)).Kind);
        Assert.True(planner.UnsafeReverseRequested);

        // Safe -> DOWN x 2 (1 -> 0 -> -1)
        var safe = fast with { SpeedKmh = 0f, Brake = 0.40f };
        var dec = planner.Evaluate(MakeInput(safe, TcuSelector.R));
        Assert.Equal(ShiftDecisionKind.Down, dec.Kind);
        Assert.Equal(2, dec.Steps);
        Assert.Equal(ShiftDecisionReason.SelectorReverse, dec.Reason);
        Assert.False(planner.UnsafeReverseRequested);
    }

    [Fact]
    public void SelectorNeutral_ShiftsToNeutralFrom1stOrReverse()
    {
        var planner = new ShiftPlanner();

        var from1 = new TelemetryFrame { Status = GameStatus.Live, IsFresh = true, Gear = 1, SpeedKmh = 0f, MaxRpm = 7500f };
        var d1 = planner.Evaluate(MakeInput(from1, TcuSelector.N));
        Assert.Equal(ShiftDecisionKind.Down, d1.Kind);
        Assert.Equal(1, d1.Steps);

        var fromR = from1 with { Gear = -1 };
        var dR = planner.Evaluate(MakeInput(fromR, TcuSelector.N));
        Assert.Equal(ShiftDecisionKind.Up, dR.Kind);
        Assert.Equal(1, dR.Steps);
    }
}
