using EvoCompanion.Core.Bus;
using EvoCompanion.Core.Telemetry;
using EvoCompanion.Telemetry.Mock;
using EvoCompanion.Telemetry.Mock.Recording;
using EvoCompanion.Telemetry.Mock.Scenarios;
using Xunit;

namespace EvoCompanion.Telemetry.Tests.Mock;

public sealed class TelemetryRecordReplayTests : IDisposable
{
    private readonly string _tempFile = Path.Combine(Path.GetTempPath(), $"evo_trace_{Guid.NewGuid():N}.jsonl");

    [Fact]
    public void RecordAndReplay_RoundTrip_ProducesEqualFramesAndSession()
    {
        var src = new MockTelemetrySource(new CruiseScenario(), seed: 42);
        var hub = new TelemetryHub();
        var recorded = new List<TelemetryFrame>();

        using (var recorder = new TelemetryRecorder(_tempFile))
        {
            for (var i = 0; i < 20; i++)
            {
                var frame = src.Step(0.01, hub);
                if (i == 0)
                {
                    recorder.WriteHeader(hub.CurrentSession!);
                }

                recorder.WriteFrame(frame);
                recorded.Add(frame);
            }
        }

        var replayHub = new TelemetryHub();
        var replayed = new List<TelemetryFrame>();
        var replay = new ReplayTelemetrySource(_tempFile);
        replay.ReplayAllFast(replayHub, f => replayed.Add(f));

        Assert.Equal(MockDrivetrain.DefaultSession, replayHub.CurrentSession);
        Assert.Equal(recorded.Count, replayed.Count);
        for (var i = 0; i < recorded.Count; i++)
        {
            Assert.Equal(recorded[i], replayed[i]);
        }
    }

    public void Dispose()
    {
        if (File.Exists(_tempFile))
        {
            File.Delete(_tempFile);
        }
    }
}
