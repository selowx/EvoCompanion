using System.Text.Json.Nodes;
using EvoCompanion.Core.Config;
using Xunit;

namespace EvoCompanion.Core.Tests.Config;

public sealed class ProfileManagerTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), "EvoCompanionProfiles_" + Guid.NewGuid().ToString("N"));

    [Fact]
    public void LoadOrCreate_CreatesIndentedJsonWithSchemaVersion()
    {
        var store = new JsonConfigStore(_tempDir);
        using var pm = new ProfileManager(store, TimeSpan.FromSeconds(5));

        var profile = pm.LoadOrCreate("  BMW M4/GT3  ");
        Assert.Equal("bmw_m4_gt3", profile.CarId);
        Assert.Equal(1, profile.SchemaVersion);

        var filePath = store.ResolvePath(ProfileManager.GetProfilePath("bmw_m4_gt3"));
        Assert.True(File.Exists(filePath));
        var content = File.ReadAllText(filePath);
        Assert.Contains("\n", content);
        Assert.Contains("\"schemaVersion\"", content);
    }

    [Fact]
    public void SetCarValue_DebouncedSaveFlushesOnDispose()
    {
        var store = new JsonConfigStore(_tempDir);
        using (var pm = new ProfileManager(store, TimeSpan.FromMinutes(10)))
        {
            pm.LoadOrCreate("porsche_911");
            pm.SetCarValue("ffb", "currentGainPct", JsonValue.Create(72.5));
        }

        var reloaded = store.Load<CarProfile>(ProfileManager.GetProfilePath("porsche_911"));
        Assert.Equal(72.5, reloaded.Modules["ffb"]!["currentGainPct"]!.GetValue<double>(), 3);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }
}
