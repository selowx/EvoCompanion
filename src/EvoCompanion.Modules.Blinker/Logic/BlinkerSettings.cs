namespace EvoCompanion.Modules.Blinker.Logic;

public sealed record BlinkerSettings
{
    public float ArmDeg { get; init; } = 50.0f;
    public float ReturnDeg { get; init; } = 18.0f;
    public double ArmDwell { get; init; } = 0.10;
    public double ReturnDwell { get; init; }
    public bool ScaleWithLock { get; init; } = true;
    public SteerSourceMode SteerSource { get; init; } = SteerSourceMode.Auto;
    public float WheelRotationDeg { get; init; } = 900.0f;
    public float? SteerLockDeg { get; init; }
    public TrackingSourceMode TrackingSource { get; init; } = TrackingSourceMode.Auto;
    public bool ComfortEnabled { get; init; }
    public double ComfortDuration { get; init; } = 3.0;
    public float ComfortMinSpeed { get; init; } = 50.0f;
    public double Cooldown { get; init; } = 0.35;
    public double ConfirmTimeout { get; init; } = 0.60;
    public bool HazardBlocksLR { get; init; } = true;
    public int CancelPulseMs { get; init; } = 60;
    public double ShadowDebounceSec { get; init; } = 0.05;

    public BlinkerSettings Clamp()
    {
        var arm = Math.Clamp(ArmDeg, 20.0f, 360.0f);
        var ret = Math.Clamp(ReturnDeg, 0.0f, Math.Max(0.0f, arm - 10.0f));
        float? lockDeg = SteerLockDeg.HasValue
            ? Math.Clamp(SteerLockDeg.Value, 180.0f, 1800.0f)
            : null;

        return this with
        {
            ArmDeg = arm,
            ReturnDeg = ret,
            ArmDwell = Math.Clamp(ArmDwell, 0.0, 2.0),
            ReturnDwell = Math.Clamp(ReturnDwell, 0.0, 0.5),
            WheelRotationDeg = Math.Clamp(WheelRotationDeg, 180.0f, 1800.0f),
            SteerLockDeg = lockDeg,
            ComfortDuration = Math.Clamp(ComfortDuration, 0.5, 15.0),
            ComfortMinSpeed = Math.Clamp(ComfortMinSpeed, 0.0f, 300.0f),
            Cooldown = Math.Clamp(Cooldown, 0.05, 5.0),
            ConfirmTimeout = Math.Clamp(ConfirmTimeout, 0.10, 5.0),
            CancelPulseMs = Math.Clamp(CancelPulseMs, 20, 300),
            ShadowDebounceSec = Math.Clamp(ShadowDebounceSec, 0.0, 0.50)
        };
    }
}
