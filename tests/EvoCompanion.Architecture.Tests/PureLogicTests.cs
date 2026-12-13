using System.IO;
using Xunit;

namespace EvoCompanion.Architecture.Tests;

public sealed class PureLogicTests
{
    private static readonly string[] ForbiddenTokens =
    [
        "System.Windows",
        "DllImport",
        "LibraryImport",
        "DateTime.Now",
        "DateTime.UtcNow",
        "Stopwatch",
        "Thread.Sleep",
        "Task.Delay"
    ];

    [Fact]
    public void ModuleLogic_ShouldNotContainImpureApis()
    {
        var root = RepoPaths.FindRepoRoot();
        var srcDir = Path.Combine(root, "src");
        var violations = new List<string>();

        foreach (var moduleDir in Directory.EnumerateDirectories(srcDir, "EvoCompanion.Modules.*"))
        {
            var logicDir = Path.Combine(moduleDir, "Logic");
            foreach (var file in RepoPaths.EnumerateCSharpFiles(logicDir))
            {
                var lines = File.ReadAllLines(file);
                for (var i = 0; i < lines.Length; i++)
                {
                    var line = lines[i];
                    foreach (var token in ForbiddenTokens)
                    {
                        if (line.Contains(token, StringComparison.Ordinal))
                        {
                            var rel = Path.GetRelativePath(root, file);
                            violations.Add($"{rel}:{i + 1} contains impure token '{token}'");
                        }
                    }
                }
            }
        }

        Assert.True(violations.Count == 0, string.Join(Environment.NewLine, violations));
    }
}
