using System.IO.MemoryMappedFiles;
using System.Runtime.CompilerServices;
using EvoCompanion.Core.Telemetry;
using EvoCompanion.Telemetry.AcEvo;
using EvoCompanion.Telemetry.AcEvo.Interop;
using Xunit;

namespace EvoCompanion.Telemetry.Tests.AcEvo;

public sealed class SharedMemoryReaderTests
{
    [Fact]
    public void TryOpen_WhenMapsMissing_StaysWaitingWithoutCreating()
    {
        var id = Guid.NewGuid().ToString("N");
        var opts = new AcEvoAdapterOptions
        {
            PhysicsMapName = $@"Local\evocompanion_test_missing_p_{id}",
            GraphicsMapName = $@"Local\evocompanion_test_missing_g_{id}",
            StaticMapName = $@"Local\evocompanion_test_missing_s_{id}"
        };

        using var reader = new SharedMemoryReader(opts);
        Assert.False(reader.TryOpen());
        Assert.Equal(TelemetrySourceState.Waiting, reader.State);
    }

    [Fact]
    public void TryOpenAndRead_ValidTestMaps_ReadsStructsReadOnly()
    {
        var id = Guid.NewGuid().ToString("N");
        var pName = $@"Local\evocompanion_test_p_{id}";
        var gName = $@"Local\evocompanion_test_g_{id}";
        var sName = $@"Local\evocompanion_test_s_{id}";

        using var pMap = MemoryMappedFile.CreateNew(pName, Unsafe.SizeOf<AcEvoPhysics>());
        using var gMap = MemoryMappedFile.CreateNew(gName, Unsafe.SizeOf<AcEvoGraphics>());
        using var sMap = MemoryMappedFile.CreateNew(sName, Unsafe.SizeOf<AcEvoStatic>());

        using var pAcc = pMap.CreateViewAccessor();
        using var gAcc = gMap.CreateViewAccessor();
        using var sAcc = sMap.CreateViewAccessor();

        var physIn = new AcEvoPhysics { PacketId = 77, Gear = 3, Rpms = 6100, SpeedKmh = 142.5f };
        var gfxIn = new AcEvoGraphics { PacketId = 12, Status = AcEvoConstants.AcLive, MaxGears = 6 };
        var stIn = new AcEvoStatic { TrackLengthM = 5793f };

        pAcc.Write(0, ref physIn);
        gAcc.Write(0, ref gfxIn);
        sAcc.Write(0, ref stIn);

        var opts = new AcEvoAdapterOptions
        {
            PhysicsMapName = pName,
            GraphicsMapName = gName,
            StaticMapName = sName
        };

        using var reader = new SharedMemoryReader(opts);
        Assert.True(reader.TryOpen());
        Assert.Equal(TelemetrySourceState.Connected, reader.State);

        Assert.True(reader.TryReadPhysics(out var physOut));
        Assert.Equal(77, physOut.PacketId);
        Assert.Equal(3, physOut.Gear);
        Assert.Equal(6100, physOut.Rpms);
        Assert.Equal(142.5f, physOut.SpeedKmh, 3);

        Assert.True(reader.TryReadGraphics(out var gfxOut));
        Assert.Equal(12, gfxOut.PacketId);
        Assert.Equal(6u, gfxOut.MaxGears);

        Assert.True(reader.TryReadStatic(out var stOut));
        Assert.Equal(5793f, stOut.TrackLengthM, 3);
    }

    [Fact]
    public void TryOpen_UndersizedMap_FaultsWithLayoutMismatch()
    {
        var id = Guid.NewGuid().ToString("N");
        var pName = $@"Local\evocompanion_test_small_p_{id}";
        var gName = $@"Local\evocompanion_test_small_g_{id}";
        var sName = $@"Local\evocompanion_test_small_s_{id}";

        // Intentionally smaller than AcEvoGraphics (Windows rounds MMF capacity to 4096B page; Graphics requires 4900B)
        using var pMap = MemoryMappedFile.CreateNew(pName, Unsafe.SizeOf<AcEvoPhysics>());
        using var gMap = MemoryMappedFile.CreateNew(gName, 64);
        using var sMap = MemoryMappedFile.CreateNew(sName, Unsafe.SizeOf<AcEvoStatic>());

        var opts = new AcEvoAdapterOptions
        {
            PhysicsMapName = pName,
            GraphicsMapName = gName,
            StaticMapName = sName
        };

        using var reader = new SharedMemoryReader(opts);
        Assert.False(reader.TryOpen());
        Assert.Equal(TelemetrySourceState.Faulted, reader.State);
        Assert.Contains("layout mismatch", reader.FaultReason, StringComparison.OrdinalIgnoreCase);
    }
}
