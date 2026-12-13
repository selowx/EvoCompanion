using EvoCompanion.Core.Actions;
using EvoCompanion.Core.Config;
using EvoCompanion.Core.Input;
using Xunit;

namespace EvoCompanion.Core.Tests.Config;

public sealed class JsonConfigStoreTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), "EvoCompanionTests_" + Guid.NewGuid().ToString("N"));

    [Fact]
    public void SaveAndLoad_AppSettingsAndBindings_RoundTripsWithPolymorphicKindAndSchemaVersion()
    {
        var store = new JsonConfigStore(_tempDir);
        var settings = new AppSettings
        {
            TickHz = 90,
            TelemetrySource = TelemetrySourceKind.Mock,
            MockScenario = "cruise",
            EnabledModules = new Dictionary<string, bool> { ["tcu"] = true }
        };

        store.Save("settings.json", settings);
        var loaded = store.Load<AppSettings>("settings.json");

        Assert.Equal(1, loaded.SchemaVersion);
        Assert.Equal(90, loaded.TickHz);
        Assert.Equal(TelemetrySourceKind.Mock, loaded.TelemetrySource);
        Assert.Equal("cruise", loaded.MockScenario);
        Assert.True(loaded.EnabledModules["tcu"]);

        var rawSettings = File.ReadAllText(store.ResolvePath("settings.json"));
        Assert.Contains("\"schemaVersion\"", rawSettings);

        var bindings = new BindingsFile
        {
            Inputs = new Dictionary<string, List<InputBinding>>
            {
                ["tcu.paddle_up"] = [new DirectInputButtonBinding("dev-1", 5), new KeyInputBinding(0x1E, true)],
                ["blinker.steer_axis"] = [new DirectInputAxisBinding("dev-1", 0, Invert: true, Deadzone: 0.05f)]
            },
            Actions = new Dictionary<string, OutputBinding>
            {
                ["tcu.shift_up"] = new KeyOutput(0x1F, false),
                ["tcu.slot_1"] = new VJoyButtonOutput(1, 3),
                ["tcu.clutch_axis"] = new VJoyAxisOutput(1, 2),
                ["tcu.gate_pt"] = new PassthroughOutput("tcu.gate_1", 1, 10)
            }
        };

        store.Save("bindings.json", bindings);
        var loadedBindings = store.Load<BindingsFile>("bindings.json");

        Assert.Equal(1, loadedBindings.SchemaVersion);
        Assert.IsType<DirectInputButtonBinding>(loadedBindings.Inputs["tcu.paddle_up"][0]);
        Assert.IsType<KeyInputBinding>(loadedBindings.Inputs["tcu.paddle_up"][1]);
        Assert.IsType<DirectInputAxisBinding>(loadedBindings.Inputs["blinker.steer_axis"][0]);
        Assert.IsType<KeyOutput>(loadedBindings.Actions["tcu.shift_up"]);
        Assert.IsType<VJoyButtonOutput>(loadedBindings.Actions["tcu.slot_1"]);
        Assert.IsType<VJoyAxisOutput>(loadedBindings.Actions["tcu.clutch_axis"]);
        Assert.IsType<PassthroughOutput>(loadedBindings.Actions["tcu.gate_pt"]);
    }

    [Fact]
    public void Load_UnknownFields_IgnoredCleanly()
    {
        Directory.CreateDirectory(_tempDir);
        File.WriteAllText(
            Path.Combine(_tempDir, "settings.json"),
            """
            {
              "schemaVersion": 1,
              "tickHz": 100,
              "futureExperimentalFlag": true,
              "nestedUnknown": { "a": 1 }
            }
            """);

        var store = new JsonConfigStore(_tempDir);
        var loaded = store.Load<AppSettings>("settings.json");

        Assert.Equal(100, loaded.TickHz);
    }

    [Fact]
    public void Load_MalformedJson_BacksUpFileAndReturnsDefaultsWithoutThrowing()
    {
        Directory.CreateDirectory(_tempDir);
        var path = Path.Combine(_tempDir, "settings.json");
        File.WriteAllText(path, "{ not valid json !!!");

        var store = new JsonConfigStore(_tempDir);
        var loaded = store.Load<AppSettings>("settings.json");

        Assert.Equal(120, loaded.TickHz);
        Assert.False(File.Exists(path));
        var backups = Directory.GetFiles(_tempDir, "settings.json.bad-*");
        Assert.Single(backups);
    }

    [Fact]
    public void AppSettings_Sanitize_ClampsInvalidTickHz()
    {
        Assert.Equal(30, (new AppSettings { TickHz = 5 }).Sanitize().TickHz);
        Assert.Equal(240, (new AppSettings { TickHz = 1000 }).Sanitize().TickHz);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }
}
