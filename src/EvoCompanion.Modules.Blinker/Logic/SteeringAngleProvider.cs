using EvoCompanion.Core.Input;
using EvoCompanion.Core.Telemetry;

namespace EvoCompanion.Modules.Blinker.Logic;

public static class SteeringAngleProvider
{
    public const string SteerAxisInputId = "blinker.steer_axis";

    public static SteeringReading Resolve(
        TelemetryFrame frame,
        SessionInfo? session,
        IInputState inputState,
        BlinkerSettings settings,
        float? estimatedLockDeg = null)
    {
        var telemetryLock = settings.SteerLockDeg ?? session?.SteerLockDeg ?? estimatedLockDeg;
        var available = false;
        var angleDeg = 0.0f;
        var effectiveLock = telemetryLock ?? settings.WheelRotationDeg;

        if (settings.SteerSource is SteerSourceMode.Auto or SteerSourceMode.Telemetry)
        {
            if (frame.SteerDegrees.HasValue && float.IsFinite(frame.SteerDegrees.Value))
            {
                angleDeg = frame.SteerDegrees.Value;
                effectiveLock = telemetryLock ?? settings.WheelRotationDeg;
                available = true;
            }
            else if (telemetryLock.HasValue && telemetryLock.Value > 0.0f && float.IsFinite(frame.SteerNormalized))
            {
                angleDeg = frame.SteerNormalized * (telemetryLock.Value * 0.5f);
                effectiveLock = telemetryLock.Value;
                available = true;
            }
        }

        if (!available && settings.SteerSource is SteerSourceMode.Auto or SteerSourceMode.Hardware)
        {
            var hwAxis = inputState.Axis(SteerAxisInputId);
            if (hwAxis.HasValue && float.IsFinite(hwAxis.Value))
            {
                angleDeg = hwAxis.Value * (settings.WheelRotationDeg * 0.5f);
                effectiveLock = settings.WheelRotationDeg;
                available = true;
            }
        }

        ComputeThresholds(settings, effectiveLock, out var thetaArm, out var thetaRet);

        if (!available)
        {
            var reason = settings.SteerSource switch
            {
                SteerSourceMode.Telemetry => "Telemetry steering angle unavailable (no SteerDegrees or lock)",
                SteerSourceMode.Hardware => "Hardware steering axis 'blinker.steer_axis' unbound",
                _ => "No steering angle source available"
            };
            return new SteeringReading(false, 0.0f, effectiveLock, thetaArm, thetaRet, reason);
        }

        return new SteeringReading(true, angleDeg, effectiveLock, thetaArm, thetaRet, string.Empty);
    }

    public static void ComputeThresholds(
        BlinkerSettings settings,
        float lockDeg,
        out float thetaArm,
        out float thetaRet)
    {
        if (settings.ScaleWithLock)
        {
            var scale = lockDeg / 900.0f;
            thetaArm = settings.ArmDeg * scale;
            thetaRet = settings.ReturnDeg * scale;
        }
        else
        {
            thetaArm = settings.ArmDeg;
            thetaRet = settings.ReturnDeg;
        }

        if (thetaArm < 20.0f)
        {
            thetaArm = 20.0f;
        }

        var maxRet = thetaArm - 10.0f;
        if (thetaRet > maxRet)
        {
            thetaRet = maxRet;
        }

        if (thetaRet < 0.0f)
        {
            thetaRet = 0.0f;
        }
    }

    public static float SignedProgress(float angleDeg, BlinkerDirection direction)
    {
        return direction switch
        {
            BlinkerDirection.Right => angleDeg,
            BlinkerDirection.Left => -angleDeg,
            _ => 0.0f
        };
    }
}
