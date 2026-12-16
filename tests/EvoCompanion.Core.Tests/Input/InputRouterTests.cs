using System.Text.Json;
using EvoCompanion.Core.Actions;
using EvoCompanion.Core.Config;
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

    [Fact]
    public void Route_ComboBinding_SuppressesStandaloneTriggerAndSupportsRepeatedTaps()
    {
        var bindings = new Dictionary<string, List<InputBinding>>
        {
            ["tcu.paddle_up"] = [new DirectInputButtonBinding("moza", 13)],
            ["tcu.mode_cycle"] =
            [
                new ComboInputBinding(
                [
                    new DirectInputButtonBinding("moza", 15),
                    new DirectInputButtonBinding("moza", 13)
                ])
            ]
        };

        var router = new InputRouter(bindings);

        // 1) Hold modifier button 15 -> nothing emitted yet
        Assert.Empty(router.Route(new RawInputEvent(RawInputSourceKind.DirectInputButton, "moza", 15, 1f, 1.0)));

        // 2) Tap paddle 13 while holding 15 -> fires mode_cycle ONLY, suppresses paddle_up!
        var press1 = router.Route(new RawInputEvent(RawInputSourceKind.DirectInputButton, "moza", 13, 1f, 1.1));
        Assert.Single(press1);
        Assert.Equal("tcu.mode_cycle", press1[0].Id);
        Assert.Equal(LogicalInputEventType.Pressed, press1[0].Type);
        Assert.True(router.State.IsHeld("tcu.mode_cycle"));
        Assert.False(router.State.IsHeld("tcu.paddle_up"));

        // 3) Release paddle 13 while still holding 15 -> releases mode_cycle ONLY (no stray paddle_up release)
        var rel1 = router.Route(new RawInputEvent(RawInputSourceKind.DirectInputButton, "moza", 13, 0f, 1.2));
        Assert.Single(rel1);
        Assert.Equal("tcu.mode_cycle", rel1[0].Id);
        Assert.Equal(LogicalInputEventType.Released, rel1[0].Type);
        Assert.False(router.State.IsHeld("tcu.mode_cycle"));

        // 4) Second tap of paddle 13 while STILL holding 15 -> fires mode_cycle AGAIN!
        var press2 = router.Route(new RawInputEvent(RawInputSourceKind.DirectInputButton, "moza", 13, 1f, 1.3));
        Assert.Single(press2);
        Assert.Equal("tcu.mode_cycle", press2[0].Id);
        Assert.Equal(LogicalInputEventType.Pressed, press2[0].Type);

        // 5) Release modifier 15 first, then paddle 13 -> clean release of mode_cycle, no stray paddle_up
        var relMod = router.Route(new RawInputEvent(RawInputSourceKind.DirectInputButton, "moza", 15, 0f, 1.4));
        Assert.Single(relMod);
        Assert.Equal("tcu.mode_cycle", relMod[0].Id);
        Assert.Equal(LogicalInputEventType.Released, relMod[0].Type);
        Assert.Empty(router.Route(new RawInputEvent(RawInputSourceKind.DirectInputButton, "moza", 13, 0f, 1.5)));

        // 6) Standalone paddle 13 press without modifier -> fires paddle_up immediately
        var solo = router.Route(new RawInputEvent(RawInputSourceKind.DirectInputButton, "moza", 13, 1f, 2.0));
        Assert.Single(solo);
        Assert.Equal("tcu.paddle_up", solo[0].Id);
        Assert.Equal(LogicalInputEventType.Pressed, solo[0].Type);
    }

    [Fact]
    public void Route_ComboBinding_SupportsMixedWheelAndKeyboardAndSpecificityPriority()
    {
        var bindings = new Dictionary<string, List<InputBinding>>
        {
            ["tcu.mode_cycle"] =
            [
                new ComboInputBinding(
                [
                    new DirectInputButtonBinding("moza", 15),
                    new KeyInputBinding(0x32, false) // M key
                ])
            ],
            ["core.kill_switch"] =
            [
                new ComboInputBinding(
                [
                    new DirectInputButtonBinding("moza", 15),
                    new DirectInputButtonBinding("moza", 18),
                    new KeyInputBinding(0x32, false)
                ])
            ]
        };

        var router = new InputRouter(bindings);

        // Hold Btn 15 + Btn 18, then press M -> 3-part kill_switch wins over 2-part mode_cycle
        Assert.Empty(router.Route(new RawInputEvent(RawInputSourceKind.DirectInputButton, "moza", 15, 1f, 1.0)));
        Assert.Empty(router.Route(new RawInputEvent(RawInputSourceKind.DirectInputButton, "moza", 18, 1f, 1.05)));
        var hit3 = router.Route(new RawInputEvent(RawInputSourceKind.Key, "kb", 0x32, 1f, 1.10));
        Assert.Single(hit3);
        Assert.Equal("core.kill_switch", hit3[0].Id);
        Assert.Equal(LogicalInputEventType.Pressed, hit3[0].Type);

        // Release M & Btn 18, then press M with only Btn 15 held -> 2-part mode_cycle fires
        router.Route(new RawInputEvent(RawInputSourceKind.Key, "kb", 0x32, 0f, 1.2));
        router.Route(new RawInputEvent(RawInputSourceKind.DirectInputButton, "moza", 18, 0f, 1.25));
        var hit2 = router.Route(new RawInputEvent(RawInputSourceKind.Key, "kb", 0x32, 1f, 1.3));
        Assert.Single(hit2);
        Assert.Equal("tcu.mode_cycle", hit2[0].Id);
    }

    [Fact]
    public void BindingsFile_ComboInputBinding_RoundTripsThroughJson()
    {
        var file = new BindingsFile
        {
            Inputs = new Dictionary<string, List<InputBinding>>
            {
                ["tcu.mode_cycle"] =
                [
                    new ComboInputBinding(
                    [
                        new DirectInputButtonBinding("63d5d730-1976-11f1-8001-444553540000", 15),
                        new DirectInputButtonBinding("63d5d730-1976-11f1-8001-444553540000", 13)
                    ])
                ]
            }
        };

        var json = JsonSerializer.Serialize(file, JsonConfigStore.DefaultOptions);
        var loaded = JsonSerializer.Deserialize<BindingsFile>(json, JsonConfigStore.DefaultOptions);

        Assert.NotNull(loaded);
        var combo = Assert.IsType<ComboInputBinding>(Assert.Single(loaded!.Inputs["tcu.mode_cycle"]));
        Assert.Equal(2, combo.Parts.Count);
        Assert.Equal(new DirectInputButtonBinding("63d5d730-1976-11f1-8001-444553540000", 15), combo.Parts[0]);
        Assert.Equal(new DirectInputButtonBinding("63d5d730-1976-11f1-8001-444553540000", 13), combo.Parts[1]);
    }
}
