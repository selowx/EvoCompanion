using EvoCompanion.Core.Bus;
using EvoCompanion.Core.Input;
using EvoCompanion.Core.Modules;
using EvoCompanion.Core.Tests.Fakes;
using EvoCompanion.Core.Timing;
using EvoCompanion.Input.Windows.DirectInput;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace EvoCompanion.Core.Tests.Input;

public sealed class RouterIntegrationTests
{
    [Fact]
    public void RawInputEvents_RoutedIntoModuleHost_DeliverFilteredEventsAndState()
    {
        var bindings = new Dictionary<string, List<InputBinding>>
        {
            ["tcu.paddle_up"] = [new DirectInputButtonBinding("wheel-guid", 5)],
            ["blinker.left"] = [new KeyInputBinding(0x1E, Extended: false)]
        };

        var router = new InputRouter(bindings);
        var clock = new ManualClock(1.0);
        var hub = new TelemetryHub();
        var diag = new DiagnosticsHub(clock);
        var host = new ModuleHost(
            clock,
            hub,
            _ => new FakeActionSink(),
            diag,
            new FakeSettingsView(),
            new FakeSettingsWriter(),
            NullLoggerFactory.Instance,
            router.State);

        var tcu = new FakeModule("tcu", r =>
            r.DeclareInput(new LogicalInputDef("tcu.paddle_up", "Paddle Up", InputKind.Button)));
        var blinker = new FakeModule("blinker", r =>
            r.DeclareInput(new LogicalInputDef("blinker.left", "Left", InputKind.Button)));

        host.Add(tcu);
        host.Add(blinker);
        host.StartAll();

        var routed = new List<LogicalInputEvent>();
        router.Route(new RawInputEvent(RawInputSourceKind.DirectInputButton, "wheel-guid", 5, 1f, 1.0), routed);
        router.Route(new RawInputEvent(RawInputSourceKind.Key, "keyboard", 0x1E, 1f, 1.01, false), routed);

        foreach (var ev in routed)
        {
            host.EnqueueInput(ev);
        }

        host.Tick();

        Assert.Single(tcu.ReceivedInputs[0]);
        Assert.Equal("tcu.paddle_up", tcu.ReceivedInputs[0][0].Id);
        Assert.Single(blinker.ReceivedInputs[0]);
        Assert.Equal("blinker.left", blinker.ReceivedInputs[0][0].Id);
        Assert.True(router.State.IsHeld("tcu.paddle_up"));
        Assert.True(router.State.IsHeld("blinker.left"));
    }

    [Theory]
    [InlineData("vJoy Device", true)]
    [InlineData("Virtual vjoy Controller", true)]
    [InlineData("MOZA R9 Base", false)]
    [InlineData("Fanatec ClubSport Wheel", false)]
    [InlineData(null, false)]
    public void DeviceCatalog_IsExcludedDevice_ExcludesVJoyToPreventFeedbackLoops(string? productName, bool expected)
    {
        Assert.Equal(expected, DeviceCatalog.IsExcludedDevice(productName));
    }

    [Fact]
    [Trait("Category", "Manual")]
    public void DeviceCatalog_EnumerateRealHardware_SucceedsWithoutVJoy()
    {
        var devices = DeviceCatalog.EnumerateDevices();
        Assert.DoesNotContain(devices, d => d.ProductName.Contains("vJoy", StringComparison.OrdinalIgnoreCase));
    }
}
