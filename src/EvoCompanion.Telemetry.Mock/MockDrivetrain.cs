using EvoCompanion.Core.Telemetry;
using EvoCompanion.Telemetry.Mock.Scenarios;

namespace EvoCompanion.Telemetry.Mock;

public sealed class MockDrivetrain
{
    private static readonly float[] ForwardRatios = [3.6f, 2.2f, 1.6f, 1.25f, 1.0f, 0.82f];
    private const float ReverseRatio = 3.4f;
    private const float FinalDrive = 3.9f;
    private const float TyreRadiusMeters = 0.33f;
    private const float IdleRpm = 900f;
    public const float MaxRpmValue = 7500f;
    public const double ShiftDurationSeconds = 0.080;

    private readonly Random _rng;
    private readonly double _shiftDuration;

    private double _time;
    private long _sequence;
    private float _speedMs; // signed: negative in reverse
    private int _gear = 1;
    private float _rpm = IdleRpm;
    private float _ffbGain = 1.0f;
    private IndicatorState _indicators = IndicatorState.Off;

    private bool _shifting;
    private int _targetGear = 1;
    private double _shiftCompletesAt;

    public MockDrivetrain(int seed = 42, double shiftDurationSeconds = ShiftDurationSeconds)
    {
        _rng = new Random(seed);
        _shiftDuration = shiftDurationSeconds;
    }

    public static SessionInfo DefaultSession { get; } = new(
        CarId: "mock_car",
        CarDisplayName: "Mock Sport Coupe",
        TrackId: "mock_circuit",
        StaticMaxRpm: MaxRpmValue,
        MaxGear: ForwardRatios.Length,
        SteerLockDeg: 900f);

    public int Gear => _gear;
    public float SpeedKmh => Math.Abs(_speedMs) * 3.6f;
    public float Rpm => _rpm;
    public float FfbGain => _ffbGain;
    public IndicatorState Indicators => _indicators;
    public bool IsShifting => _shifting;

    public static float ExpectedRpmForSpeed(int gear, float speedKmh)
    {
        var ratio = GetGearRatio(gear);
        if (ratio <= 0f)
        {
            return IdleRpm;
        }

        var speedMs = Math.Abs(speedKmh) / 3.6f;
        var wheelCircumference = 2f * MathF.PI * TyreRadiusMeters;
        var wheelRpm = (speedMs / wheelCircumference) * 60f;
        return Math.Clamp(wheelRpm * FinalDrive * ratio, IdleRpm, MaxRpmValue + 200f);
    }

    public static float GetGearRatio(int gear)
    {
        if (gear == -1)
        {
            return ReverseRatio;
        }

        if (gear >= 1 && gear <= ForwardRatios.Length)
        {
            return ForwardRatios[gear - 1];
        }

        return 0f;
    }

    public void SetInitialState(int gear, float speedKmh, float ffbGain = 1.0f)
    {
        _gear = Math.Clamp(gear, -1, ForwardRatios.Length);
        _targetGear = _gear;
        _shifting = false;
        _speedMs = (_gear == -1 ? -1f : 1f) * Math.Max(0f, speedKmh) / 3.6f;
        _ffbGain = Math.Clamp(ffbGain, 0.2f, 1.5f);
        _rpm = ExpectedRpmForSpeed(_gear, speedKmh);
    }

    public void ApplyCommand(MockGameCommand command)
    {
        switch (command.Kind)
        {
            case MockGameCommandKind.ShiftUp:
                RequestGearChange(Math.Min(_targetGear + 1, ForwardRatios.Length));
                break;

            case MockGameCommandKind.ShiftDown:
                var next = _targetGear - 1;
                if (next < -1)
                {
                    next = -1;
                }

                // Prevent reverse at speed
                if (next == -1 && SpeedKmh > 5f)
                {
                    next = 0;
                }

                RequestGearChange(next);
                break;

            case MockGameCommandKind.Slot:
                var slot = Math.Clamp(command.GearSlot, -1, ForwardRatios.Length);
                if (slot == -1 && SpeedKmh > 5f)
                {
                    break;
                }

                RequestGearChange(slot);
                break;

            case MockGameCommandKind.IndicatorLeftToggle:
                if (_indicators != IndicatorState.Hazard)
                {
                    _indicators = _indicators == IndicatorState.Left ? IndicatorState.Off : IndicatorState.Left;
                }

                break;

            case MockGameCommandKind.IndicatorRightToggle:
                if (_indicators != IndicatorState.Hazard)
                {
                    _indicators = _indicators == IndicatorState.Right ? IndicatorState.Off : IndicatorState.Right;
                }

                break;

            case MockGameCommandKind.HazardToggle:
                _indicators = _indicators == IndicatorState.Hazard ? IndicatorState.Off : IndicatorState.Hazard;
                break;

            case MockGameCommandKind.FfbGainUp:
                _ffbGain = Math.Clamp(_ffbGain + 0.05f, 0.2f, 1.5f);
                break;

            case MockGameCommandKind.FfbGainDown:
                _ffbGain = Math.Clamp(_ffbGain - 0.05f, 0.2f, 1.5f);
                break;
        }
    }

    public TelemetryFrame Step(double dt, in ScenarioInput input, out HighRateSample highRateSample)
    {
        if (dt < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(dt));
        }

        _time += dt;
        _sequence++;

        if (input.Command is { } cmd)
        {
            ApplyCommand(cmd);
        }

        if (_shifting && _time >= _shiftCompletesAt)
        {
            _shifting = false;
            _gear = _targetGear;
        }

        var throttle = Math.Clamp(input.Throttle, 0f, 1f);
        var brake = Math.Clamp(input.Brake, 0f, 1f);
        var clutch = Math.Clamp(input.Clutch, 0f, 1f);

        var ratio = _shifting ? 0f : GetGearRatio(_gear);
        var engaged = ratio > 0f && clutch < 0.8f;

        // Compute current speed-derived RPM before applying drive torque
        var speedAbs = Math.Abs(_speedMs);
        var wheelCirc = 2f * MathF.PI * TyreRadiusMeters;
        var drivenRpm = engaged ? (speedAbs / wheelCirc) * 60f * FinalDrive * ratio : IdleRpm;

        var limiterActive = drivenRpm >= MaxRpmValue;
        var effectiveThrottle = limiterActive ? 0f : throttle;

        // Torque curve peaking around 5500 RPM
        var rpmNorm = Math.Clamp(drivenRpm / MaxRpmValue, 0f, 1.1f);
        var torqueFactor = 0.65f + 0.45f * MathF.Sin(Math.Clamp(rpmNorm, 0f, 1f) * MathF.PI * 0.85f);

        var driveAccel = 0f;
        if (engaged && !_shifting)
        {
            var dir = _gear == -1 ? -1f : 1f;
            driveAccel = dir * torqueFactor * effectiveThrottle * ratio * 2.2f * (1f - clutch);
        }

        var drag = 0.12f + 0.00042f * speedAbs * speedAbs;
        var brakeDecel = brake * 12.5f;
        var resistance = drag + brakeDecel;

        var prevSpeed = _speedMs;
        if (_speedMs > 0f)
        {
            _speedMs = Math.Max(0f, _speedMs + (driveAccel - resistance) * (float)dt);
        }
        else if (_speedMs < 0f)
        {
            _speedMs = Math.Min(0f, _speedMs + (driveAccel + resistance) * (float)dt);
        }
        else
        {
            if (Math.Abs(driveAccel) > brakeDecel + 0.05f)
            {
                _speedMs += driveAccel * (float)dt;
            }
        }

        // Apply optional crash speed-drop
        if (input.SpeedDropMs > 0f)
        {
            var sign = Math.Sign(_speedMs);
            _speedMs = sign * Math.Max(0f, Math.Abs(_speedMs) - input.SpeedDropMs);
        }

        var longG = dt > 1e-6 ? ((_speedMs - prevSpeed) / (float)dt) / 9.80665f : 0f;
        longG += input.LongGBonus;

        var newSpeedAbs = Math.Abs(_speedMs);
        if (engaged)
        {
            var baseRpm = (newSpeedAbs / wheelCirc) * 60f * FinalDrive * ratio;
            _rpm = Math.Clamp(baseRpm + input.WheelspinRpmBonus, IdleRpm, MaxRpmValue + 100f);
        }
        else
        {
            var targetFreeRpm = IdleRpm + throttle * (MaxRpmValue - IdleRpm) * 0.85f;
            _rpm += (targetFreeRpm - _rpm) * Math.Clamp((float)dt * 8f, 0f, 1f);
        }

        var latG = (newSpeedAbs * newSpeedAbs * input.Curvature) / 9.80665f + input.LatGBonus;
        var vertG = 1.0f + input.VertGBonus;

        var steerDeg = input.SteerDegrees ?? Math.Clamp(latG * 55f, -450f, 450f);
        var steerNorm = Math.Clamp(steerDeg / 450f, -1f, 1f);

        var noise = (float)(_rng.NextDouble() * 0.04 - 0.02);
        var rawAligning = Math.Clamp(latG * 0.55f, -1.2f, 1.2f) + noise + input.FfbSpike;
        var finalFf = Math.Clamp(_ffbGain * rawAligning, -1.0f, 1.0f);

        var rearSlip = input.WheelspinRpmBonus > 0f ? 0.35f : (input.AbsActive ? 0.20f : 0.02f);
        var frontSlip = input.AbsActive ? 0.25f : 0.02f;

        var speedKmh = newSpeedAbs * 3.6f;

        highRateSample = new HighRateSample(
            Timestamp: _time,
            Sequence: _sequence,
            FinalFf: finalFf,
            LatG: latG,
            LongG: longG,
            VertG: vertG,
            SpeedKmh: speedKmh,
            Brake: brake);

        return new TelemetryFrame
        {
            Sequence = _sequence,
            Timestamp = _time,
            Status = input.Status,
            IsFresh = true,
            Gear = _gear,
            Rpm = _rpm,
            MaxRpm = MaxRpmValue,
            SpeedKmh = speedKmh,
            Throttle = throttle,
            Brake = brake,
            Clutch = clutch,
            SteerNormalized = steerNorm,
            SteerDegrees = steerDeg,
            LatG = latG,
            LongG = longG,
            VertG = vertG,
            WheelSlip = new WheelQuad<float>(frontSlip, frontSlip, rearSlip, rearSlip),
            AbsActive = input.AbsActive,
            TcActive = input.WheelspinRpmBonus > 0f,
            InPit = input.InPit,
            FinalFf = finalFf,
            Indicators = _indicators
        };
    }

    private void RequestGearChange(int targetGear)
    {
        if (targetGear == _targetGear && (_shifting || _gear == targetGear))
        {
            return;
        }

        _targetGear = targetGear;
        if (_shiftDuration <= 0.0)
        {
            _gear = targetGear;
            _shifting = false;
            return;
        }

        _shifting = true;
        _gear = 0; // Neutral during shift, matching real telemetry
        _shiftCompletesAt = _time + _shiftDuration;
    }
}
