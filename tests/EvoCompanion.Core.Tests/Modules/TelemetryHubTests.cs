using EvoCompanion.Core.Bus;
using EvoCompanion.Core.Telemetry;
using Xunit;

namespace EvoCompanion.Core.Tests.Modules;

public sealed class TelemetryHubTests
{
    [Fact]
    public void PublishAndSession_UpdatesLatestAndRaisesEvent()
    {
        var hub = new TelemetryHub();
        SessionInfo? observed = null;
        hub.SessionChanged += s => observed = s;

        var frame = new TelemetryFrame { Sequence = 42, SpeedKmh = 120f };
        hub.Publish(frame);
        Assert.Equal(42, hub.Latest.Sequence);

        var session = new SessionInfo("bmw_m4", "BMW M4", "brands_hatch", 7200, 6, 540);
        hub.PublishSession(session);
        Assert.Equal(session, hub.CurrentSession);
        Assert.Equal(session, observed);
    }

    [Fact]
    public void PushAndDrainHighRate_TransfersSamples()
    {
        var hub = new TelemetryHub(16);
        for (var i = 0; i < 5; i++)
        {
            var s = new HighRateSample(i * 0.003, i, 0.2f * i, 0f, 0f, 1f, 80f, 0f);
            Assert.True(hub.PushHighRate(in s));
        }

        var list = new List<HighRateSample>();
        Assert.Equal(5, hub.DrainHighRate(list));
        Assert.Equal(4, list[^1].Sequence);
    }
}
