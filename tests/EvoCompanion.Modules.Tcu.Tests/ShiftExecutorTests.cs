using EvoCompanion.Core.Actions;
using EvoCompanion.Modules.Tcu.Logic;
using Xunit;

namespace EvoCompanion.Modules.Tcu.Tests;

public sealed class ShiftExecutorTests
{
    private sealed class RecordingSink : IActionSink
    {
        public List<(string Id, int? Ms)> Pulses { get; } = [];
        public int ReleaseAllCount { get; private set; }

        public long Pulse(string id, int? ms = null) { Pulses.Add((id, ms)); return Pulses.Count; }
        public long Hold(string id) => 0;
        public long Release(string id) => 0;
        public long SetAxis(string id, float v) => 0;
        public void ReleaseAll() => ReleaseAllCount++;
    }

    [Fact]
    public void Executor_MultiStepShift_WaitsForConfirmationAndInterPulseSpacing()
    {
        var executor = new ShiftExecutor();
        var settings = new TcuSettings { PulseMs = 40, ConfirmTimeout = 0.5, InterPulse = 0.06 };
        var sink = new RecordingSink();

        Assert.True(executor.TryStart(new ShiftDecision(ShiftDecisionKind.Down, 2, ShiftDecisionReason.Kickdown), 4, 1.0, settings, sink));
        Assert.Single(sink.Pulses);
        Assert.Equal(ShiftExecutor.ActionShiftDown, sink.Pulses[0].Id);
        Assert.True(executor.IsPending);
        Assert.Equal(3, executor.ExpectedGear);

        // Gear confirms at 1.08
        executor.Update(currentGear: 3, now: 1.08, settings, sink);
        Assert.False(executor.IsPending);
        Assert.True(executor.IsBusy);
        Assert.Single(sink.Pulses); // Must wait interPulse (0.06 s)

        // At 1.13 -> still waiting
        executor.Update(currentGear: 3, now: 1.13, settings, sink);
        Assert.Single(sink.Pulses);

        // At 1.15 -> emits 2nd pulse
        executor.Update(currentGear: 3, now: 1.15, settings, sink);
        Assert.Equal(2, sink.Pulses.Count);
        Assert.Equal(2, executor.ExpectedGear);

        // Confirm gear 2
        executor.Update(currentGear: 2, now: 1.23, settings, sink);
        Assert.False(executor.IsBusy);
        Assert.Equal(2, executor.ShiftCount);
    }

    [Fact]
    public void Executor_TwoConsecutiveFailedUpsAtSameGear_LearnsGmax()
    {
        var executor = new ShiftExecutor();
        var settings = new TcuSettings { ConfirmTimeout = 0.5 };
        var sink = new RecordingSink();
        int? learnedMax = null;

        // First failed UP at gear 6 -> suspends 2 s
        executor.TryStart(new ShiftDecision(ShiftDecisionKind.Up, 1, ShiftDecisionReason.Upshift), 6, 1.0, settings, sink);
        executor.Update(currentGear: 6, now: 1.55, settings, sink, onMaxGearLearned: g => learnedMax = g);
        Assert.Null(learnedMax);
        Assert.True(executor.IsSuspended(2.0));

        // After suspension expires, second failed UP at gear 6 -> learns Gmax = 6!
        Assert.True(executor.TryStart(new ShiftDecision(ShiftDecisionKind.Up, 1, ShiftDecisionReason.Upshift), 6, 4.0, settings, sink));
        executor.Update(currentGear: 6, now: 4.55, settings, sink, onMaxGearLearned: g => learnedMax = g);

        Assert.Equal(6, learnedMax);
    }
}
