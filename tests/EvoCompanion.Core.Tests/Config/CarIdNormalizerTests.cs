using EvoCompanion.Core.Config;
using Xunit;

namespace EvoCompanion.Core.Tests.Config;

public sealed class CarIdNormalizerTests
{
    [Theory]
    [InlineData(null, "unknown")]
    [InlineData("", "unknown")]
    [InlineData("   ", "unknown")]
    [InlineData("///", "unknown")]
    [InlineData("  Ferrari 296 GT3 ", "ferrari_296_gt3")]
    [InlineData("porsche:911*rs?", "porsche_911_rs")]
    public void Normalize_VariousInputs_ProducesSafeLowercaseId(string? input, string expected)
    {
        Assert.Equal(expected, CarIdNormalizer.Normalize(input));
    }
}
