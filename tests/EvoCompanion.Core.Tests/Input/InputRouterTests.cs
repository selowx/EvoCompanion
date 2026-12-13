using EvoCompanion.Core.Actions;
using EvoCompanion.Core.Input;
using Xunit;

namespace EvoCompanion.Core.Tests.Input;

public sealed class InputRouterTests
{
    [Fact]
    public void Route_FanOut_EmitsMultipleLogicalInputsForSingleRawEvent()
    {
        var bindings = new Dictionary<string, List<InputBinding>>
        {
            ["tcu.paddle_up"] = [new DirectInputButtonBinding("wheel-1", 4)],
            ["blinker.right"] = [new DirectInputButtonBinding("wheel-1", 4)]
        };

        var router = new InputRouter(bindings);
        var raw = new RawInputEvent(RawInputSourceKind.DirectInputButton, "wheel-1", 4, 1f, 1.5);

        var events = router.Route(in raw);

        Assert.Equal(2, events.Count);
        Assert.Contains(events, e => e.Id == "tcu.paddle_up" && e.Type == LogicalInputEventType.Pressed);
        Assert.Contains(events, e => e.Id == "blinker.right" && e.Type == LogicalInputEventType.Pressed);
        Assert.True(router.State.IsHeld("tcu.paddle_up"));
        Assert.True(router.State.IsHeld("blinker.right"));
    }

    [Fact]
    public void Route_Axis_AppliesInvertAndDeadzoneNormalization()
    {
        var bindings = new Dictionary<string, List<InputBinding>>
        {
            ["blinker.steer_axis"] = [new DirectInputAxisBinding("wheel-1", 0, Invert: true, Deadzone: 0.2f)]
        };

        var router = new InputRouter(bindings);

        // Within deadzone -> 0
        var ev1 = router.Route(new RawInputEvent(RawInputSourceKind.DirectInputAxis, "wheel-1", 0, 0.15f, 1.0));
        Assert.Single(ev1);
        Assert.Equal(0f, ev1[0].Value, 5);

        // Outside deadzone, inverted: raw +0.6 -> inverted -0.6 -> (0.6 - 0.2) / 0.8 = -0.5
        var ev2 = router.Route(new RawInputEvent(RawInputSourceKind.DirectInputAxis, "wheel-1", 0, 0.6f, 1.1));
        Assert.Single(ev2);
        Assert.Equal(-0.5f, ev2[0].Value, 5);
        Assert.Equal(-0.5f, router.State.Axis("blinker.steer_axis")!.Value, 5);
    }

    [Fact]
    public void Route_KeyAndPassthrough_FiresPassthroughEvent()
    {
        var pt = new PassthroughOutput("tcu.gate_1", 1, 10);
        var bindings = new Dictionary<string, List<InputBinding>>
        {
            ["tcu.gate_1"] = [new KeyInputBinding(0x02, Extended: false)]
        };
        var passthroughs = new Dictionary<string, PassthroughOutput>
        {
            ["tcu.gate_1"] = pt
        };

        var router = new InputRouter(bindings, passthroughs);
        var seen = new List<(string Id, bool Pressed)>();
        router.PassthroughRequested += (id, pressed, _) => seen.Add((id, pressed));

        router.Route(new RawInputEvent(RawInputSourceKind.Key, "kb", 0x02, 1f, 2.0, Extended: false));
        router.Route(new RawInputEvent(RawInputSourceKind.Key, "kb", 0x02, 0f, 2.1, Extended: false));

        Assert.Equal([("tcu.gate_1", true), ("tcu.gate_1", false)], seen);
    }
}
