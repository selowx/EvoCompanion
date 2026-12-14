using Microsoft.Extensions.Logging;

namespace EvoCompanion.Modules.Tcu.Logic;

public sealed record TcuModeProfile
{
    public const float MinAggressivenessOffset = -0.15f;
    public const float MaxAggressivenessOffset = 0.15f;

    public float[] UpshiftRpmRatio { get; init; } = [0.30f, 0.36f, 0.48f, 0.65f, 0.88f];
    public float[] DownshiftRpmRatio { get; init; } = [0.18f, 0.22f, 0.30f, 0.40f, 0.55f];
    public float AggressivenessOffset { get; init; }
    public double DwellUp { get; init; } = 0.25;
    public double DwellDown { get; init; } = 0.30;
    public double CooldownUp { get; init; } = 1.0;
    public double CooldownDown { get; init; } = 0.8;
    public double LockDownAfterUp { get; init; } = 2.0;
    public double LiftHold { get; init; } = 1.0;
    public float RBrake { get; init; } = 0.55f;
    public float RKickdown { get; init; } = 0.80f;
    public int MaxSkip { get; init; } = 2;

    public float ClampedAggressiveness => Math.Clamp(AggressivenessOffset, MinAggressivenessOffset, MaxAggressivenessOffset);

    public float EffectiveRBrake(float rOverRev) =>
        Math.Clamp(RBrake + ClampedAggressiveness * 0.75f, 0.35f, rOverRev);

    public double EffectiveDwellUp =>
        Math.Clamp(DwellUp * (1.0 - ClampedAggressiveness * 2.0), 0.03, 0.60);

    public double EffectiveDwellDown =>
        Math.Clamp(DwellDown * (1.0 - ClampedAggressiveness * 2.0), 0.05, 0.60);

    public (float[] Up, float[] Down) ComputeEffectiveCurveArrays(float maxUpshiftCeiling = 0.98f)
    {
        var offset = ClampedAggressiveness;
        var up = new float[ShiftCurves.Breakpoints.Length];
        var dn = new float[ShiftCurves.Breakpoints.Length];
        var ceiling = Math.Clamp(maxUpshiftCeiling, 0.50f, 0.99f);

        for (var i = 0; i < ShiftCurves.Breakpoints.Length; i++)
        {
            var baseU = i < UpshiftRpmRatio.Length ? UpshiftRpmRatio[i] : 0.50f;
            var baseD = i < DownshiftRpmRatio.Length ? DownshiftRpmRatio[i] : 0.30f;

            var u = Math.Clamp(baseU + offset, 0.22f, ceiling);
            var d = Math.Clamp(baseD + offset * 0.85f, 0.12f, Math.Max(0.12f, u - ShiftCurves.MinGap));
            up[i] = u;
            dn[i] = d;
        }

        return (up, dn);
    }

    public ShiftCurves CreateEffectiveCurves(float maxUpshiftCeiling = 0.98f, ILogger? logger = null)
    {
        if (MathF.Abs(ClampedAggressiveness) < 1e-5f)
        {
            return new ShiftCurves(UpshiftRpmRatio, DownshiftRpmRatio, logger);
        }

        var (up, dn) = ComputeEffectiveCurveArrays(maxUpshiftCeiling);
        return new ShiftCurves(up, dn, logger);
    }

    public static TcuModeProfile CreateComfort() => new()
    {
        UpshiftRpmRatio = [0.30f, 0.36f, 0.48f, 0.65f, 0.88f],
        DownshiftRpmRatio = [0.18f, 0.22f, 0.30f, 0.40f, 0.55f],
        DwellUp = 0.25,
        DwellDown = 0.30,
        CooldownUp = 1.0,
        CooldownDown = 0.8,
        LockDownAfterUp = 2.0,
        LiftHold = 1.0,
        RBrake = 0.55f,
        RKickdown = 0.80f,
        MaxSkip = 2
    };

    public static TcuModeProfile CreateSport() => new()
    {
        UpshiftRpmRatio = [0.40f, 0.50f, 0.65f, 0.82f, 0.95f],
        DownshiftRpmRatio = [0.25f, 0.32f, 0.42f, 0.55f, 0.70f],
        DwellUp = 0.12,
        DwellDown = 0.15,
        CooldownUp = 0.6,
        CooldownDown = 0.5,
        LockDownAfterUp = 1.2,
        LiftHold = 2.0,
        RBrake = 0.72f,
        RKickdown = 0.88f,
        MaxSkip = 2
    };

    public static TcuModeProfile CreateTrack() => new()
    {
        UpshiftRpmRatio = [0.60f, 0.70f, 0.82f, 0.92f, 0.97f],
        DownshiftRpmRatio = [0.40f, 0.48f, 0.58f, 0.68f, 0.78f],
        DwellUp = 0.05,
        DwellDown = 0.08,
        CooldownUp = 0.35,
        CooldownDown = 0.3,
        LockDownAfterUp = 0.6,
        LiftHold = 3.0,
        RBrake = 0.85f,
        RKickdown = 0.92f,
        MaxSkip = 3
    };
}
