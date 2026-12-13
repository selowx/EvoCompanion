using EvoCompanion.Core.Bus;
using EvoCompanion.Core.Config;
using EvoCompanion.Core.Modules;
using EvoCompanion.Core.Tests.Fakes;
using EvoCompanion.Core.Timing;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace EvoCompanion.Core.Tests.Modules;

public sealed class ModuleCatalogTests
{
    [Fact]
    public void ModuleHost_RespectsEnabledModulesFlag_FromAppSettings()
    {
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
            NullLoggerFactory.Instance);

        var settings = new AppSettings
        {
            EnabledModules = new Dictionary<string, bool>
            {
                ["tcu"] = true,
                ["blinker"] = false
            }
        };

        var tcu = new FakeModule("tcu");
        var blinker = new FakeModule("blinker");

        host.Add(tcu, !settings.EnabledModules.TryGetValue("tcu", out var tcuOn) || tcuOn);
        host.Add(blinker, !settings.EnabledModules.TryGetValue("blinker", out var blkOn) || blkOn);
        host.StartAll();

        host.Tick();

        Assert.Equal(ModuleState.Running, host.GetState("tcu"));
        Assert.Equal(ModuleState.Disabled, host.GetState("blinker"));
        Assert.Single(tcu.Dts);
        Assert.Empty(blinker.Dts);

        // Enabling at runtime starts the module
        host.SetEnabled("blinker", true);
        clock.Advance(0.01);
        host.Tick();

        Assert.Equal(ModuleState.Running, host.GetState("blinker"));
        Assert.Single(blinker.Dts);

        // Disabling stops the module and calls ReleaseAll
        host.SetEnabled("blinker", false);
        Assert.Equal(ModuleState.Disabled, host.GetState("blinker"));
        Assert.True(blinker.Stopped);
    }

    [Fact]
    public void ModuleHost_DuplicateModuleId_Throws()
    {
        var clock = new ManualClock();
        var host = new ModuleHost(
            clock,
            new TelemetryHub(),
            _ => new FakeActionSink(),
            new DiagnosticsHub(clock),
            new FakeSettingsView(),
            new FakeSettingsWriter(),
            NullLoggerFactory.Instance);

        host.Add(new FakeModule("tcu"));
        Assert.Throws<InvalidOperationException>(() => host.Add(new FakeModule("tcu")));
    }
}
