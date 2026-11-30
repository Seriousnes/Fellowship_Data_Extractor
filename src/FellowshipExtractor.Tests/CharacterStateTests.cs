namespace FellowshipExtractor.Tests;

public sealed class CharacterStateTests
{
    [Fact]
    public void TheSettingsStateTheLowHealthFraction()
    {
        var fractions = Export.Loaded.Settings.CharacterStateHealthFractions;

        Assert.True(fractions.TryGetValue("LowHealth", out var lowHealth));
        Assert.InRange(lowHealth, 0, 1);
    }
}
