using EvoCompanion.Core.Actions;
using EvoCompanion.Modules.Tcu.Logic;
using Xunit;

namespace EvoCompanion.Modules.Tcu.Tests;

public sealed class DirectSlotTests
{
    private sealed class TrackingSlotSink : IActionSink
    {
        public HashSet<string> CurrentlyHeld { get; } = new(StringComparer.Ordinal);
        public int MaxSimultaneouslyHeld { get; private set; }
        public int ReleaseAllCalls { get; private set; }

        public long Pulse(string id, int? ms = null) => 0;

        public long Hold(string id)
        {
            CurrentlyHeld.Add(id);
            if (CurrentlyHeld.Count > MaxSimultaneouslyHeld)
            {
                MaxSimultaneouslyHeld = CurrentlyHeld.Count;
            }

            return 1;
        }

        public long Release(string id)
        {
            CurrentlyHeld.Remove(id);
            return 1;
        }

        public long SetAxis(string id, float v) => 0;

        public void ReleaseAll()
        {
            ReleaseAllCalls++;
            CurrentlyHeld.Clear();
        }
    }

    [Fact]
    public void DirectSlot_NeverHoldsTwoSlotsSimultaneously_AndAbortReleasesAll()
    {
        var executor = new ShiftExecutor();
        var settings = new TcuSettings { OutputMode = TcuOutputMode.DirectSlot };
        var sink = new TrackingSlotSink();

        // 1st -> 2nd
        Assert.True(executor.TryStart(new ShiftDecision(ShiftDecisionKind.Up, 1, ShiftDecisionReason.Upshift), 1, 1.0, settings, sink));
        Assert.Single(sink.CurrentlyHeld);
        Assert.Contains("tcu.slot_2", sink.CurrentlyHeld);
        executor.Update(2, 1.05, settings, sink);

        // 2nd -> 3rd (must release slot_2 before holding slot_3)
        Assert.True(executor.TryStart(new ShiftDecision(ShiftDecisionKind.Up, 1, ShiftDecisionReason.Upshift), 2, 2.0, settings, sink));
        Assert.Equal(1, sink.MaxSimultaneouslyHeld);
        Assert.Single(sink.CurrentlyHeld);
        Assert.Contains("tcu.slot_3", sink.CurrentlyHeld);

        // Abort (e.g. Suspended or YieldH) releases everything
        executor.Abort(sink);
        Assert.Empty(sink.CurrentlyHeld);
        Assert.Equal(1, sink.ReleaseAllCalls);
        Assert.Null(executor.HeldSlotGear);
    }
}
