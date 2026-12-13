using System.IO;
using Xunit;

namespace EvoCompanion.Architecture.Tests;

public sealed class OutputIsolationTests
{
    private static readonly string[] RestrictedTokens =
    [
        "SendInput",
        "vJoyInterface"
    ];

    [Fact]
    public void OutputApis_ShouldOnlyAppearInInputWindowsOutput()
    {
        var root = RepoPaths.FindRepoRoot();
        var allowedPrefix = Path.GetFullPath(
            Path.Combine(root, "src", "EvoCompanion.Input.Windows", "Output")) + Path.DirectorySeparatorChar;
        var dirs = new[] { Path.Combine(root, "src"), Path.Combine(root, "tools") };
        var violations = new List<string>();

        foreach (var dir in dirs)
        {
            foreach (var file in RepoPaths.EnumerateCSharpFiles(dir))
            {
                var full = Path.GetFullPath(file);
                if (full.StartsWith(allowedPrefix, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var lines = File.ReadAllLines(file);
                for (var i = 0; i < lines.Length; i++)
                {
                    var line = lines[i];
                    foreach (var token in RestrictedTokens)
                    {
                        if (line.Contains(token, StringComparison.Ordinal))
                        {
                            var rel = Path.GetRelativePath(root, file);
                            violations.Add($"{rel}:{i + 1} contains output-only token '{token}'");
                        }
                    }
                }
            }
        }

        Assert.True(violations.Count == 0, string.Join(Environment.NewLine, violations));
    }
}
