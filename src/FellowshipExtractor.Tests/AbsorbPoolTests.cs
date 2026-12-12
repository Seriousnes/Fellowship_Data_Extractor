using System.Text.Json.Nodes;

using Fellowship.SDK.Models;

namespace FellowshipExtractor.Tests;

public sealed class AbsorbPoolTests
{
    private static JsonObject Effect(int id) =>
        Export.Loaded.Documents.Single(document => document.Type == EntityType.Effect && document.Id == id).Body;

    [Theory]
    [InlineData(2172)]
    [InlineData(2240)]
    public void AnAbsorbComponentStatingNoFlagHasTheConstructorsFlags(int id)
    {
        var pool = Effect(id)["absorbPool"]!;

        Assert.True((bool)pool["useAbsorptionMultipliers"]!);
        Assert.True((bool)pool["useAscensionScaling"]!);
        Assert.Equal("CasterStats", (string)pool["casualPowerScaling"]!);
    }

    [Fact]
    public void AnEffectWithNoAbsorbComponentHasNoPool() => Assert.Null(Effect(2291)["absorbPool"]);

    [Fact]
    public void TheSettingsStateThePoolAtActivation() =>
        Assert.Contains("M × R × I × O × (1 + X) × P", Export.Loaded.Settings.DamageAbsorption.PoolText);
}
