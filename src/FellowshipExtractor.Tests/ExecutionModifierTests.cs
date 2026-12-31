using System.Text.Json.Nodes;

namespace FellowshipExtractor.Tests;

public sealed class ExecutionModifierTests
{
    private const int MeasuredStrike = 1273;
    private const int HighwindArrow = 1885;
    private const int LunarlightSalvo = 1877;
    private const int CullingStrike = 1762;
    private const int Incinerate = 1829;

    private const string Multiplicitive = "Multiplicitive";

    private static JsonObject Effect(int id) =>
        Export.Loaded.Documents
            .Where(document => document.Type == EntityType.Effect && document.Id == id)
            .Select(document => document.Body)
            .FirstOrDefault()
        ?? throw new InvalidOperationException($"Effect {id} is not in the export. Either the id moved or the effect is gone.");

    private static IEnumerable<JsonObject> Modifiers(JsonObject document) =>
        (document["executionModifiers"]?.AsArray() ?? []).Select(modifier => modifier!.AsObject());

    private static JsonObject DamageScale(int id) =>
        Assert.Single(Modifiers(Effect(id)), modifier => (string?)modifier["attribute"] == "DamageScale");

    [Theory]
    [InlineData(MeasuredStrike, 2, "CharacterStatus.Warmaster.Talent.LightMelee.Tier3b.LightMeleeProc")]
    [InlineData(HighwindArrow, 2, "CustomGrantedTags.Bowguy.Talent.CastedProjectileHeavyDamage.StacksMoreDamageAndBounces.Proc")]
    [InlineData(LunarlightSalvo, 1.3, "Talents.Bowguy.InstantMarkTarget.IncreasedDamage")]
    [InlineData(CullingStrike, 1.1, "CustomGrantedTags.Ink.CostReductionBuff.SelfBuff")]
    public void A_fixed_damage_scale_has_its_op_its_value_and_the_source_tag_it_needs(int id, double value, string tag)
    {
        var modifier = DamageScale(id);

        Assert.Equal(Multiplicitive, (string)modifier["op"]!);
        Assert.Equal(value, (double)modifier["value"]!);
        Assert.Equal([tag], modifier["sourceRequireTags"]!.AsArray().Select(required => (string)required!));
    }

    [Fact]
    public void A_custom_calculation_names_its_class()
    {
        var modifier = DamageScale(Incinerate);

        Assert.Equal(Multiplicitive, (string)modifier["op"]!);
        Assert.Equal("GMMC_Firemage_ChanneledForwardAoeDamage_DotStackingDamageScale", (string)modifier["calculation"]!);
    }

    [Fact]
    public void Every_execution_modifier_names_an_attribute_or_a_transient_aggregator_and_not_both()
    {
        var modifiers = Export.Loaded.Documents.SelectMany(document => Modifiers(document.Body)).ToArray();

        Assert.NotEmpty(modifiers);
        Assert.All(modifiers, modifier => Assert.True((modifier["attribute"] is null) != (modifier["transient"] is null)));
    }

    [Fact]
    public void Every_execution_modifier_has_a_value_a_row_or_a_calculation()
    {
        var modifiers = Export.Loaded.Documents.SelectMany(document => Modifiers(document.Body));

        Assert.All(modifiers, modifier =>
            Assert.True(modifier["value"] is not null || modifier["row"] is not null || modifier["calculation"] is not null));
    }
}
