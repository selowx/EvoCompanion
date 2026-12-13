using System.IO;
using Xunit;

namespace EvoCompanion.Architecture.Tests;

public sealed class ForbiddenApiTests
{
    private static readonly string[] ForbiddenTokens =
    [
        "MemoryMappedFile.CreateNew",
        "MemoryMappedFile.CreateOrOpen",
        "MemoryMappedFile.CreateFromFile",
        "CreateFileMapping",
        "FILE_MAP_WRITE",
        "FILE_MAP_ALL_ACCESS",
        "WriteProcessMemory",
        "OpenProcess"
    ];

    [Fact]
    public void SrcAndTools_ShouldNotContainForbiddenApis()
    {
        var root = RepoPaths.FindRepoRoot();
        var dirs = new[] { Path.Combine(root, "src"), Path.Combine(root, "tools") };
        var violations = new List<string>();

        foreach (var dir in dirs)
        {
            foreach (var file in RepoPaths.EnumerateCSharpFiles(dir))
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
                            violations.Add($"{rel}:{i + 1} contains forbidden token '{token}'");
                        }
                    }
                }
            }
        }

        Assert.True(violations.Count == 0, string.Join(Environment.NewLine, violations));
    }
}
