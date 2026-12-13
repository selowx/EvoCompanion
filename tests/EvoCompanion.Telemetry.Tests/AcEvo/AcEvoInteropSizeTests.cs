using System.Runtime.CompilerServices;
using EvoCompanion.Telemetry.AcEvo.Interop;
using Xunit;

namespace EvoCompanion.Telemetry.Tests.AcEvo;

public sealed class AcEvoInteropSizeTests
{
    [Fact]
    public void SubStructs_MatchHeaderStaticAsserts()
    {
        Assert.Equal(AcEvoConstants.ExpectedTyreStateSize, Unsafe.SizeOf<SmEvoTyreState>());
        Assert.Equal(AcEvoConstants.ExpectedDamageStateSize, Unsafe.SizeOf<SmEvoDamageState>());
        Assert.Equal(AcEvoConstants.ExpectedPitInfoSize, Unsafe.SizeOf<SmEvoPitInfo>());
        Assert.Equal(AcEvoConstants.ExpectedElectronicsSize, Unsafe.SizeOf<SmEvoElectronics>());
        Assert.Equal(AcEvoConstants.ExpectedInstrumentationSize, Unsafe.SizeOf<SmEvoInstrumentation>());
        Assert.Equal(AcEvoConstants.ExpectedSessionStateSize, Unsafe.SizeOf<SmEvoSessionState>());
        Assert.Equal(AcEvoConstants.ExpectedTimingStateSize, Unsafe.SizeOf<SmEvoTimingState>());
        Assert.Equal(AcEvoConstants.ExpectedAssistsStateSize, Unsafe.SizeOf<SmEvoAssistsState>());
    }

    [Fact]
    public void RootStructs_MatchDocumentedPack4Sizes()
    {
        Assert.Equal(AcEvoConstants.ExpectedPhysicsSize, Unsafe.SizeOf<AcEvoPhysics>());
        Assert.Equal(AcEvoConstants.ExpectedStaticSize, Unsafe.SizeOf<AcEvoStatic>());
        Assert.Equal(AcEvoConstants.ExpectedGraphicsSize, Unsafe.SizeOf<AcEvoGraphics>());
    }
}
