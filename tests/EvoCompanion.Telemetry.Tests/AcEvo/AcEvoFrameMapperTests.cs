using System.Text;
using EvoCompanion.Core.Telemetry;
using EvoCompanion.Telemetry.AcEvo;
using EvoCompanion.Telemetry.AcEvo.Interop;
using Xunit;

namespace EvoCompanion.Telemetry.Tests.AcEvo;

public sealed class AcEvoFrameMapperTests
{
    [Theory]
    [InlineData(0, -1)]
    [InlineData(1, 0)]
    [InlineData(2, 1)]
    [InlineData(3, 2)]
    [InlineData(7, 6)]
    public void NormalizeGear_ConvertsAcEvoRawToNormalized(int raw, int expected)
    {
        Assert.Equal(expected, AcEvoFrameMapper.NormalizeGear(raw));
    }

    [Theory]
    [InlineData(AcEvoConstants.AcOff, GameStatus.Menu)]
    [InlineData(AcEvoConstants.AcReplay, GameStatus.Replay)]
    [InlineData(AcEvoConstants.AcLive, GameStatus.Live)]
    [InlineData(AcEvoConstants.AcPause, GameStatus.Paused)]
    public void MapStatus_ConvertsRawEnum(int raw, GameStatus expected)
    {
        Assert.Equal(expected, AcEvoFrameMapper.MapStatus(raw));
    }

    [Fact]
    public unsafe void MapFrame_AppliesMaxRpmFallbackSteerSignAccGAndIndicators()
    {
        var phys = new AcEvoPhysics
        {
            PacketId = 10,
            Gear = 4, // 3rd
            Rpms = 5000,
            CurrentMaxRpm = 0, // force fallback
            SpeedKmh = 110f,
            Gas = 0.8f,
            Brake = 0.1f,
            Clutch = 0.0f,
            SteerAngle = 0.5f,
            FinalFF = 0.7f
        };
        phys.AccG[0] = 1.2f;
        phys.AccG[1] = -0.4f;
        phys.AccG[2] = 1.0f;

        var gfx = new AcEvoGraphics
        {
            Status = AcEvoConstants.AcLive,
            SteerDegrees = 90
        };
        gfx.Instrumentation.DirectionLightRight = 1;

        var options = new AcEvoAdapterOptions
        {
            SteerSign = -1f,
            AccGMap = new AccGAxisMap(LatIndex: 1, LatSign: -1f, LongIndex: 0, LongSign: 1f, VertIndex: 2, VertSign: 1f),
            FfbScale = 0.5f,
            IndicatorFieldsAvailable = true
        };

        var frame = AcEvoFrameMapper.MapFrame(in phys, in gfx, 5.0, true, 8200f, options);

        Assert.Equal(3, frame.Gear);
        Assert.Equal(8200f, frame.MaxRpm);
        Assert.Equal(-0.5f, frame.SteerNormalized, 5);
        Assert.Equal(-90f, frame.SteerDegrees);
        Assert.Equal(0.4f, frame.LatG, 5);
        Assert.Equal(1.2f, frame.LongG, 5);
        Assert.Equal(1.0f, frame.VertG, 5);
        Assert.Equal(0.35f, frame.FinalFf, 5);
        Assert.Equal(IndicatorState.Right, frame.Indicators);

        // With IndicatorFieldsAvailable=false -> null
        var frameNoInd = AcEvoFrameMapper.MapFrame(in phys, in gfx, 5.0, true, 8200f, options with { IndicatorFieldsAvailable = false });
        Assert.Null(frameNoInd.Indicators);
    }

    [Fact]
    public unsafe void MapSession_NormalizesCarAndTrackIds()
    {
        var phys = new AcEvoPhysics { CurrentMaxRpm = 8500 };
        var gfx = new AcEvoGraphics { MaxGears = 6 };
        var st = new AcEvoStatic();

        WriteAscii(gfx.CarModel, "  Porsche 911 GT3  ");
        WriteAscii(st.Track, "Brands Hatch");

        var session = AcEvoFrameMapper.MapSession(in phys, in gfx, in st);

        Assert.Equal("porsche_911_gt3", session.CarId);
        Assert.Equal("Porsche 911 GT3", session.CarDisplayName);
        Assert.Equal("brands_hatch", session.TrackId);
        Assert.Equal(8500f, session.StaticMaxRpm);
        Assert.Equal(6, session.MaxGear);
    }

    [Fact]
    public unsafe void MapFrame_MapsNativeLimiterAutoShifterCarFfbMultiplierAndPitch()
    {
        var phys = new AcEvoPhysics
        {
            PacketId = 20,
            Gear = 3,
            Rpms = 6800,
            CurrentMaxRpm = 7000,
            SpeedKmh = 95f,
            Pitch = 0.085f,
            AutoShifterOn = 1
        };

        var gfx = new AcEvoGraphics
        {
            Status = AcEvoConstants.AcLive,
            IsRpmLimiterOn = 1,
            CarFfbMultiplier = 0.72f
        };

        var frame = AcEvoFrameMapper.MapFrame(in phys, in gfx, 1.0, true, 7000f, new AcEvoAdapterOptions());

        Assert.True(frame.RpmLimiterActive);
        Assert.True(frame.GameAutoShifterOn);
        Assert.Equal(0.72f, frame.CarFfbMultiplier);
        Assert.Equal(0.085f, frame.PitchRad);

        // Zero or invalid CarFfbMultiplier maps to null
        gfx.CarFfbMultiplier = 0.0f;
        var frameZeroMult = AcEvoFrameMapper.MapFrame(in phys, in gfx, 1.1, true, 7000f, new AcEvoAdapterOptions());
        Assert.Null(frameZeroMult.CarFfbMultiplier);
    }

    [Fact]
    public unsafe void MapFrame_ComputesBodySlipDegFromLocalVelocity()
    {
        var phys = new AcEvoPhysics { PacketId = 30, Gear = 3, SpeedKmh = 72f };
        // vLat = 5.0 m/s, vLong = 18.66 m/s -> atan2(5, 18.66) ≈ +15.0 deg
        phys.LocalVelocity[0] = 5.0f;
        phys.LocalVelocity[1] = 0.0f;
        phys.LocalVelocity[2] = 18.660254f;

        var gfx = new AcEvoGraphics { Status = AcEvoConstants.AcLive };
        var frame = AcEvoFrameMapper.MapFrame(in phys, in gfx, 1.0, true, 7000f, new AcEvoAdapterOptions());

        Assert.NotNull(frame.BodySlipDeg);
        Assert.InRange(frame.BodySlipDeg!.Value, 14.5f, 15.5f);
    }

    private static unsafe void WriteAscii(byte* dst, string text)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        for (var i = 0; i < bytes.Length; i++)
        {
            dst[i] = bytes[i];
        }

        dst[bytes.Length] = 0;
    }
}
