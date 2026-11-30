using System.Text.Json.Nodes;

namespace FellowshipExtractor.Tests;

/// <summary>A custom duration calculation testing its source's tags states the duration under each tag.</summary>
public sealed class DurationsByTagTests
{
    private const int SpiritOfHeroism = 2277;

    private static JsonObject Effect(int id) =>
        Export.Loaded.Documents.Single(document => document.Type == EntityType.Effect && document.Id == id).Body;

    [Fact]
    public void TheSpiritBuffLastsLongerUnderEachHeroismGemTag()
    {
        var effect = Effect(SpiritOfHeroism);
        var byTag = effect["durationsByTag"]!.AsObject();

        Assert.Equal(20, effect["duration"]!.GetValue<double>());
        Assert.Equal(26, byTag["Gems.Heroism.DurationBonus.Small"]!.GetValue<double>());
        Assert.Equal(38, byTag["Gems.Heroism.DurationBonus.Medium"]!.GetValue<double>());
    }
}
