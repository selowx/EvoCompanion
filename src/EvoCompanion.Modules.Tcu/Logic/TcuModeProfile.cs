using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;

namespace EvoCompanion.Modules.Tcu.Logic;

public sealed record TcuModeProfile
{
    public const float MinAggressivenessOffset = -0.15f;
    public const float MaxAggressivenessOffset = 0.15f;

    public float[] UpshiftRpmRatio { get; init; } = [0.30f, 0.36f, 0.48f, 0.65f, 0.88f];
    public float[] DownshiftRpmRatio { get; init; } = [0.18f, 0.22f, 0.30f, 0.36f, 0.46f];
    public float AggressivenessOffset { get; init; }
    public double DwellUp { get; init; } = 0.25;
    public double DwellDown { get; init; } = 0.42;
    public double CooldownUp { get; init; } = 1.0;
    public double CooldownDown { get; init; } = 1.0;
    public double LockDownAfterUp { get; init; } = 2.4;
    public double LiftHold { get; init; } = 1.0;
    public float RBrake { get; init; } = 0.42f;
    public double? DwellBrake { get; init; }
    public double? CooldownBrake { get; init; }
    public float? BrakeMinDecelLongG { get; init; }
    public float RKickdown { get; init; } = 0.74f;
    public int MaxSkip { get; init; } = 2;

    [JsonIgnore]
    public float ClampedAggressiveness => Math.Clamp(AggressivenessOffset, MinAggressivenessOffset, MaxAggressivenessOffset);

    public float EffectiveRBrake(float rOverRev) =>
        Math.Clamp(RBrake + ClampedAggressiveness * 0.75f, 0.28f, rOverRev);

    [JsonIgnore]
    public double EffectiveDwellUp =>
        Math.Clamp(DwellUp * (1.0 - ClampedAggressiveness * 2.0), 0.03, 0.60);

    [JsonIgnore]
    public double EffectiveDwellDown =>
        Math.Clamp(DwellDown * (1.0 - ClampedAggressiveness * 2.0), 0.05, 0.80);

    [JsonIgnore]
    public double EffectiveDwellBrake =>
        DwellBrake is { } v && double.IsFinite(v) ? Math.Clamp(v, 0.0, 0.60) : 0.0;

    [JsonIgnore]
    public double EffectiveCooldownBrake =>
        CooldownBrake is { } v && double.IsFinite(v) ? Math.Clamp(v, 0.10, 2.0) : 0.25;

    [JsonIgnore]
    public float EffectiveBrakeMinDecelLongG =>
        BrakeMinDecelLongG is { } v && float.IsFinite(v) ? Math.Clamp(v, -1.0f, -0.10f) : -0.15f;

    public TcuModeProfile WithBrakingDefaultsFor(TcuMode mode)
    {
        var defDwell = mode switch
        {
            TcuMode.Comfort => 0.15,
            TcuMode.Sport => 0.10,
            _ => 0.0
        };
        var defCooldown = mode switch
        {
            TcuMode.Comfort => 0.65,
            TcuMode.Sport => 0.45,
            _ => 0.25
        };
        var defMinLongG = mode switch
        {
            TcuMode.Comfort => -0.35f,
            TcuMode.Sport => -0.30f,
            _ => -0.15f
        };

        if (DwellBrake.HasValue && CooldownBrake.HasValue && BrakeMinDecelLongG.HasValue)
        {
            return this;
        }

        return this with
        {
            DwellBrake = DwellBrake ?? defDwell,
            CooldownBrake = CooldownBrake ?? defCooldown,
            BrakeMinDecelLongG = BrakeMinDecelLongG ?? defMinLongG
        };
    }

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
        DownshiftRpmRatio = [0.18f, 0.22f, 0.30f, 0.36f, 0.46f],
        DwellUp = 0.25,
        DwellDown = 0.42,
        CooldownUp = 1.0,
        CooldownDown = 1.0,
        LockDownAfterUp = 2.4,
        LiftHold = 1.0,
        RBrake = 0.42f,
        DwellBrake = 0.15,
        CooldownBrake = 0.65,
        BrakeMinDecelLongG = -0.35f,
        RKickdown = 0.74f,
        MaxSkip = 2
    };

    public static TcuModeProfile CreateSport() => new()
    {
        UpshiftRpmRatio = [0.40f, 0.50f, 0.65f, 0.82f, 0.95f],
        DownshiftRpmRatio = [0.22f, 0.27f, 0.35f, 0.45f, 0.58f],
        DwellUp = 0.12,
        DwellDown = 0.25,
        CooldownUp = 0.6,
        CooldownDown = 0.75,
        LockDownAfterUp = 1.6,
        LiftHold = 2.0,
        RBrake = 0.56f,
        DwellBrake = 0.10,
        CooldownBrake = 0.45,
        BrakeMinDecelLongG = -0.30f,
        RKickdown = 0.84f,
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
        DwellBrake = 0.0,
        CooldownBrake = 0.25,
        BrakeMinDecelLongG = -0.15f,
        RKickdown = 0.92f,
        MaxSkip = 3
    };
}
