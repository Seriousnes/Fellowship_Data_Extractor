namespace Fellowship.Codex.Tests;

[Collection(Corpus.Name)]
public class ExpertiseFactTests(Export export)
{
    private string? Multiplier(EntityType type, int id) =>
        export.View.Facts(export.Store.All(type, id)[0]).SingleOrDefault(fact => fact.Label == "Expertise Multiplier").Value;

    [Theory]
    [InlineData(EntityType.LegendaryPower, 411, "Absorb")]
    [InlineData(EntityType.Ability, 1500, "Absorb")]
    [InlineData(EntityType.Effect, 2172, "Absorb")]
    [InlineData(EntityType.Effect, 2551, "Absorb")]
    [InlineData(EntityType.Effect, 1349, "Damage")]
    [InlineData(EntityType.Effect, 1319, "Healing")]
    public void A_scaled_quantity_is_named(EntityType type, int id, string quantities) =>
        Assert.Equal(quantities, Multiplier(type, id));

    [Fact]
    public void An_item_names_the_quantities_of_the_power_it_grants()
    {
        var chest = export.Store.Entities.OfType<Fellowship.SDK.Documents.ItemDocument>()
            .First(item => item.Grants is { Type: EntityType.LegendaryPower, Id: 411 });

        Assert.Contains(export.View.Facts(chest), fact => fact is { Label: "Expertise Multiplier", Value: "Absorb" });
    }

    [Theory]
    [InlineData(1804)]
    [InlineData(1826)]
    public void An_effect_with_no_multiplier_prints_none(int id) =>
        Assert.Equal("None", Multiplier(EntityType.Effect, id));

    [Theory]
    [InlineData(181)]
    [InlineData(889)]
    public void A_creature_effect_prints_no_multiplier(int id) =>
        Assert.Null(Multiplier(EntityType.Effect, id));
}
