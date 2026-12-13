using System.Reflection;
using NetArchTest.Rules;
using Xunit;

namespace EvoCompanion.Architecture.Tests;

public sealed class LayeringTests
{
    private static readonly Assembly CoreAssembly = typeof(Core.AssemblyMarker).Assembly;
    private static readonly Assembly TcuAssembly = typeof(Modules.Tcu.AssemblyMarker).Assembly;
    private static readonly Assembly BlinkerAssembly = typeof(Modules.Blinker.AssemblyMarker).Assembly;
    private static readonly Assembly FfbAssembly = typeof(Modules.Ffb.AssemblyMarker).Assembly;

    [Fact]
    public void Core_ShouldNotDependOnPlatformOrHigherLayers()
    {
        var forbidden = new[]
        {
            "System.Windows",
            "Microsoft.Win32",
            "Vortice",
            "EvoCompanion.Telemetry",
            "EvoCompanion.Input",
            "EvoCompanion.Modules",
            "EvoCompanion.UI",
            "EvoCompanion.App"
        };

        var result = Types.InAssembly(CoreAssembly)
            .ShouldNot()
            .HaveDependencyOnAny(forbidden)
            .GetResult();

        Assert.True(result.IsSuccessful, FormatFailure("Core", result));

        var referencedNames = CoreAssembly.GetReferencedAssemblies().Select(a => a.Name ?? string.Empty).ToList();
        foreach (var prefix in forbidden)
        {
            Assert.DoesNotContain(referencedNames, n => n.StartsWith(prefix, StringComparison.Ordinal));
        }
    }

    [Theory]
    [MemberData(nameof(ModuleAssemblies))]
    public void Modules_ShouldNotDependOnForbiddenAssemblies(string moduleName, Assembly moduleAssembly, string[] otherModules)
    {
        var forbidden = new[]
        {
            "EvoCompanion.Telemetry.AcEvo",
            "EvoCompanion.Telemetry.Mock",
            "EvoCompanion.Input.Windows",
            "EvoCompanion.App"
        }.Concat(otherModules).ToArray();

        var result = Types.InAssembly(moduleAssembly)
            .ShouldNot()
            .HaveDependencyOnAny(forbidden)
            .GetResult();

        Assert.True(result.IsSuccessful, FormatFailure(moduleName, result));

        var referencedNames = moduleAssembly.GetReferencedAssemblies().Select(a => a.Name ?? string.Empty).ToList();
        foreach (var prefix in forbidden)
        {
            Assert.DoesNotContain(referencedNames, n => n.StartsWith(prefix, StringComparison.Ordinal));
        }
    }

    public static IEnumerable<object[]> ModuleAssemblies()
    {
        yield return new object[]
        {
            "Modules.Tcu",
            TcuAssembly,
            new[] { "EvoCompanion.Modules.Blinker", "EvoCompanion.Modules.Ffb" }
        };
        yield return new object[]
        {
            "Modules.Blinker",
            BlinkerAssembly,
            new[] { "EvoCompanion.Modules.Tcu", "EvoCompanion.Modules.Ffb" }
        };
        yield return new object[]
        {
            "Modules.Ffb",
            FfbAssembly,
            new[] { "EvoCompanion.Modules.Tcu", "EvoCompanion.Modules.Blinker" }
        };
    }

    private static string FormatFailure(string scope, TestResult result)
    {
        var names = result.FailingTypeNames ?? [];
        return $"{scope} layering violation in types: {string.Join(", ", names)}";
    }
}
