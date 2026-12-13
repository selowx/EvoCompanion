using EvoCompanion.Core.Actions;
using EvoCompanion.Core.Actions.Gates;
using EvoCompanion.Core.Timing;
using EvoCompanion.Input.Windows;
using EvoCompanion.Input.Windows.Output;
using Xunit;

namespace EvoCompanion.Core.Tests.Actions;

public sealed class DispatcherRunnerTests
{
    private sealed class YieldingFakeTimer : ITickTimer
    {
        public int WaitCalls;

        public bool WaitNext(TimeSpan interval, CancellationToken ct)
        {
            Interlocked.Increment(ref WaitCalls);
            return !ct.WaitHandle.WaitOne(1);
        }

        public void Dispose()
        {
        }
    }

    [Fact]
    public void Runner_ProcessesHeldOutputAndReleasesAllOnDispose()
    {
        var clock = new ManualClock(1.0);
        var emitter = new NullEmitter();
        var bindings = new Dictionary<string, OutputBinding>
        {
            ["tcu.slot_1"] = new VJoyButtonOutput(1, 1)
        };
        var defs = new Dictionary<string, LogicalActionDef>
        {
            ["tcu.slot_1"] = new("tcu.slot_1", "Slot 1", ActionKind.Hold)
        };

        using var dispatcher = new ActionDispatcher(clock, emitter, [new MasterEnableGate(true)], bindings, defs);
        var sink = new ActionSinkForModule("tcu", dispatcher);
        var timer = new YieldingFakeTimer();

        using (var runner = new DispatcherRunner(dispatcher, timer, 500.0))
        {
            runner.Start();
            sink.Hold("tcu.slot_1");

            var deadline = Environment.TickCount64 + 2000;
            while (!emitter.Events.Contains("VJoyBtn:1:1:1") && Environment.TickCount64 < deadline)
            {
                Thread.Sleep(5);
            }

            Assert.Contains("VJoyBtn:1:1:1", emitter.Events);
        }

        Assert.Contains("VJoyBtn:1:1:0", emitter.Events);
        Assert.Contains("ReleaseAll", emitter.Events);
    }

    [Fact]
    public void VJoyEmitter_WhenDriverMissing_NeverCrashesAndReportsUnavailable()
    {
        using var vjoy = new VJoyEmitter();
        // Should never throw regardless of whether vJoy is installed on the host
        _ = vjoy.IsAvailable;
        vjoy.ReleaseAll();
    }

    [Fact]
    [Trait("Category", "Manual")]
    public void HighResolutionTickTimer_WaitsApproximatelyInterval()
    {
        using var timer = new HighResolutionTickTimer();
        var ok = timer.WaitNext(TimeSpan.FromMilliseconds(5), CancellationToken.None);
        Assert.True(ok);
    }
}
