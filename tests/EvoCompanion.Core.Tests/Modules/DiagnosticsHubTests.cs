using EvoCompanion.Core.Modules;
using EvoCompanion.Core.Timing;
using Xunit;

namespace EvoCompanion.Core.Tests.Modules;

public sealed class DiagnosticsHubTests
{
    private sealed record SampleDiag(int Value);

    [Fact]
    public void PublishAndTryGet_LatestWinsPerModuleAndType()
    {
        var hub = new DiagnosticsHub();
        hub.Publish("tcu", new SampleDiag(1));
        hub.Publish("tcu", new SampleDiag(2));

        Assert.True(hub.TryGet<SampleDiag>("tcu", out var snap));
        Assert.Equal(2, snap!.Value);
        Assert.False(hub.TryGet<SampleDiag>("blinker", out _));
    }

    [Fact]
    public void Notify_ExceedingMaxNotifications_BoundsQueueAt256()
    {
        var clock = new ManualClock(10.0);
        var hub = new DiagnosticsHub(clock);
        for (var i = 0; i < 300; i++)
        {
            hub.Notify("tcu", NotificationLevel.Info, $"msg-{i}");
        }

        var list = new List<NotificationMessage>();
        var count = hub.DrainNotifications(list);

        Assert.Equal(DiagnosticsHub.MaxNotifications, count);
        Assert.Equal("msg-299", list[^1].Text);
        Assert.Equal(10.0, list[0].Timestamp);
    }
}
