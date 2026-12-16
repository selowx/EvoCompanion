using EvoCompanion.Core.Config;
using EvoCompanion.Core.Telemetry;
using EvoCompanion.Telemetry.AcEvo.Interop;

namespace EvoCompanion.Telemetry.AcEvo;

public static class AcEvoFrameMapper
{
    public static int NormalizeGear(int rawGear) => rawGear - 1;

    public static GameStatus MapStatus(int rawStatus) => rawStatus switch
    {
        AcEvoConstants.AcLive => GameStatus.Live,
        AcEvoConstants.AcPause => GameStatus.Paused,
        AcEvoConstants.AcReplay => GameStatus.Replay,
        _ => GameStatus.Menu
    };

    public static unsafe SessionInfo MapSession(
        in AcEvoPhysics physics,
        in AcEvoGraphics graphics,
        in AcEvoStatic staticData)
    {
        string rawCar;
        fixed (byte* pCar = graphics.CarModel)
        {
            rawCar = AcEvoConstants.ReadFixedAscii(pCar, 33);
        }

        string rawTrack;
        fixed (byte* pTrack = staticData.Track)
        {
            rawTrack = AcEvoConstants.ReadFixedAscii(pTrack, 33);
        }

        var carId = CarIdNormalizer.Normalize(rawCar);
        var trackId = CarIdNormalizer.Normalize(rawTrack);
        var staticMaxRpm = ResolveMaxRpm(in physics, in graphics, 0f);
        int? maxGear = graphics.MaxGears > 0 ? (int)graphics.MaxGears : null;

        return new SessionInfo(
            CarId: carId,
            CarDisplayName: string.IsNullOrWhiteSpace(rawCar) ? carId : rawCar.Trim(),
            TrackId: trackId,
            StaticMaxRpm: staticMaxRpm,
            MaxGear: maxGear,
            SteerLockDeg: null); // VERIFY: check if steering lock is exposed in a future AC EVO update
    }

    public static unsafe TelemetryFrame MapFrame(
        in AcEvoPhysics physics,
        in AcEvoGraphics graphics,
        double timestamp,
        bool isFresh,
        float fallbackStaticMaxRpm,
        AcEvoAdapterOptions options,
        string? cachedPerformanceModeName = null)
    {
        var accG = options.AccGMap;
        float latG, longG, vertG;
        fixed (float* pAccG = physics.AccG)
        {
            latG = ReadAxis(pAccG, accG.LatIndex) * accG.LatSign;
            longG = ReadAxis(pAccG, accG.LongIndex) * accG.LongSign;
            vertG = ReadAxis(pAccG, accG.VertIndex) * accG.VertSign;
        }

        WheelQuad<float> slip;
        if (options.UseSlipRatio)
        {
            fixed (float* pSlip = physics.SlipRatio)
            {
                slip = new WheelQuad<float>(pSlip[0], pSlip[1], pSlip[2], pSlip[3]);
            }
        }
        else
        {
            fixed (float* pSlip = physics.WheelSlip)
            {
                slip = new WheelQuad<float>(pSlip[0], pSlip[1], pSlip[2], pSlip[3]);
            }
        }

        var steerRaw = physics.SteerAngle * options.SteerSign;
        float steerNorm;
        float? steerDeg;
        if (options.SteerIsNormalized)
        {
            steerNorm = Math.Clamp(steerRaw, -1f, 1f);
            steerDeg = options.UseGraphicsSteerDegrees
                ? graphics.SteerDegrees * options.SteerSign
                : null;
        }
        else
        {
            steerDeg = steerRaw;
            steerNorm = Math.Clamp(steerRaw / 450f, -1f, 1f);
        }

        IndicatorState? indicators = null;
        if (options.IndicatorFieldsAvailable)
        {
            var inst = graphics.Instrumentation;
            if (inst.WarningLights != 0 || (inst.DirectionLightLeft != 0 && inst.DirectionLightRight != 0))
            {
                indicators = IndicatorState.Hazard;
            }
            else if (inst.DirectionLightLeft != 0)
            {
                indicators = IndicatorState.Left;
            }
            else if (inst.DirectionLightRight != 0)
            {
                indicators = IndicatorState.Right;
            }
            else
            {
                indicators = IndicatorState.Off;
            }
        }

        var inPit = graphics.IsInPitBox != 0 || graphics.IsInPitLane != 0 || graphics.CarLocation == 1;
        var maxRpm = ResolveMaxRpm(in physics, in graphics, fallbackStaticMaxRpm);
        var perfName = cachedPerformanceModeName;
        if (perfName is null)
        {
            fixed (byte* pMode = graphics.PerformanceModeName)
            {
                var rawMode = AcEvoConstants.ReadFixedAscii(pMode, 33);
                perfName = string.IsNullOrEmpty(rawMode) ? null : rawMode;
            }
        }

        int? perfMax = graphics.ElectronicsMaxLimit.ActivePerformanceMode > 0
            ? graphics.ElectronicsMaxLimit.ActivePerformanceMode
            : null;
        int? perfIdx = perfName is not null || perfMax.HasValue
            ? graphics.Electronics.ActivePerformanceMode
            : null;

        float? bodySlipDeg = null;
        fixed (float* pVel = physics.LocalVelocity)
        {
            var vLat = pVel[0];
            var vLong = pVel[2];
            if (float.IsFinite(vLat) && float.IsFinite(vLong))
            {
                bodySlipDeg = vLong > 2.0f
                    ? MathF.Atan2(vLat, vLong) * (180f / MathF.PI)
                    : 0f;
            }
        }

        return new TelemetryFrame
        {
            Sequence = physics.PacketId,
            Timestamp = timestamp,
            Status = MapStatus(graphics.Status),
            IsFresh = isFresh,
            Gear = NormalizeGear(physics.Gear),
            Rpm = physics.Rpms,
            MaxRpm = maxRpm,
            SpeedKmh = physics.SpeedKmh,
            Throttle = Math.Clamp(physics.Gas, 0f, 1f),
            Brake = Math.Clamp(physics.Brake, 0f, 1f),
            Clutch = Math.Clamp(physics.Clutch, 0f, 1f),
            SteerNormalized = steerNorm,
            SteerDegrees = steerDeg,
            LatG = latG,
            LongG = longG,
            VertG = vertG,
            WheelSlip = slip,
            AbsActive = physics.AbsInAction != 0 || graphics.AbsActive != 0,
            TcActive = physics.TcInAction != 0 || graphics.TcActive != 0,
            InPit = inPit,
            FinalFf = physics.FinalFF * options.FfbScale,
            Indicators = indicators,
            PerformanceModeName = perfName,
            PerformanceModeIndex = perfIdx,
            PerformanceModeMax = perfMax,
            RpmLimiterActive = graphics.IsRpmLimiterOn != 0,
            GameAutoShifterOn = physics.AutoShifterOn != 0,
            CarFfbMultiplier = float.IsFinite(graphics.CarFfbMultiplier) && graphics.CarFfbMultiplier > 0.05f
                ? graphics.CarFfbMultiplier
                : null,
            PitchRad = float.IsFinite(physics.Pitch) ? physics.Pitch : null,
            BodySlipDeg = bodySlipDeg
        };
    }

    public static unsafe HighRateSample MapHighRateSample(
        in AcEvoPhysics physics,
        double timestamp,
        AcEvoAdapterOptions options)
    {
        var accG = options.AccGMap;
        float latG, longG, vertG;
        fixed (float* pAccG = physics.AccG)
        {
            latG = ReadAxis(pAccG, accG.LatIndex) * accG.LatSign;
            longG = ReadAxis(pAccG, accG.LongIndex) * accG.LongSign;
            vertG = ReadAxis(pAccG, accG.VertIndex) * accG.VertSign;
        }

        return new HighRateSample(
            Timestamp: timestamp,
            Sequence: physics.PacketId,
            FinalFf: physics.FinalFF * options.FfbScale,
            LatG: latG,
            LongG: longG,
            VertG: vertG,
            SpeedKmh: physics.SpeedKmh,
            Brake: Math.Clamp(physics.Brake, 0f, 1f));
    }

    private static float ResolveMaxRpm(in AcEvoPhysics physics, in AcEvoGraphics graphics, float fallbackStaticMaxRpm)
    {
        if (physics.CurrentMaxRpm > 0)
        {
            return physics.CurrentMaxRpm;
        }

        if (fallbackStaticMaxRpm > 0f)
        {
            return fallbackStaticMaxRpm;
        }

        if (graphics.RpmPercent > 0.05f && graphics.Rpm > 0)
        {
            return graphics.Rpm / graphics.RpmPercent;
        }

        return 0f;
    }

    private static unsafe float ReadAxis(float* ptr, int index)
    {
        var clamped = index is >= 0 and <= 2 ? index : 0;
        return ptr[clamped];
    }
}
