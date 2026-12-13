using System.Text.Json.Nodes;
using EvoCompanion.Core.Config;
using Xunit;

namespace EvoCompanion.Core.Tests.Config;

public sealed class SettingsLayeringTests
{
    private sealed record NestedOpts
    {
        public int A { get; init; } = 1;
        public int B { get; init; } = 2;
    }

    private sealed record SampleModuleSettings
    {
        public int Threshold { get; init; } = 50;
        public float[] Curve { get; init; } = [0.1f, 0.5f, 0.9f];
        public NestedOpts Nested { get; init; } = new();
    }

    [Fact]
    public void LayeredSettingsView_PrecedenceDefaultsThenGlobalThenCar_AndArrayReplacement()
    {
        var globalModules = new JsonObject
        {
            ["sample"] = new JsonObject
            {
                ["threshold"] = 60,
                ["curve"] = new JsonArray(0.2f, 0.8f),
                ["nested"] = new JsonObject { ["a"] = 10 }
            }
        };

        var carModules = new JsonObject
        {
            ["sample"] = new JsonObject
            {
                ["threshold"] = 75,
                ["nested"] = new JsonObject { ["b"] = 20 }
            }
        };

        var view = new LayeredSettingsView(() => globalModules, () => carModules);
        var s = view.Get<SampleModuleSettings>("sample");

        Assert.Equal(75, s.Threshold);
        Assert.Equal([0.2f, 0.8f], s.Curve);
        Assert.Equal(10, s.Nested.A);
        Assert.Equal(20, s.Nested.B);

        // Cached until Invalidate
        carModules["sample"]!["threshold"] = 99;
        Assert.Equal(75, view.Get<SampleModuleSettings>("sample").Threshold);

        var oldVersion = view.Version;
        view.Invalidate();
        Assert.Equal(oldVersion + 1, view.Version);
        Assert.Equal(99, view.Get<SampleModuleSettings>("sample").Threshold);
    }
}
