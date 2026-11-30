namespace FellowshipExtractor.Tests;

public sealed class CharacterStateTests
{
    [Fact]
    public void TheSettingsStateTheLowHealthFractionAndItsTest()
    {
        var settings = Export.Loaded.Settings;

        Assert.Equal(0.3, settings.CharacterStateHealthFractions["LowHealth"], 6);
        Assert.Equal("Health <= MaxHealth × f", settings.CharacterStateComparisons["LowHealth"]);
        Assert.Equal(settings.CharacterStateHealthFractions.Keys.Order(), settings.CharacterStateComparisons.Keys.Order());
    }

    [Fact]
    public void TheSettingsStateTheManaRegenerationTickOnServerFrames()
    {
        var regeneration = Export.Loaded.Settings.ManaRegeneration;

        Assert.Equal(30, regeneration.ServerTickRate);
        Assert.Equal("CharacterContext.InCombat", regeneration.InCombatTag);
        Assert.Equal("ManaRegenTickTime", regeneration.TickTimeAttribute);
        Assert.Contains("ceil(T × F)", regeneration.DisplayText);
    }
}
