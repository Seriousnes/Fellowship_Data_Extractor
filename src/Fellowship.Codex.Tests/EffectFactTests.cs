using Fellowship.SDK.Documents;
using Fellowship.SDK.Models;

namespace Fellowship.Codex.Tests;

[Collection(Corpus.Name)]
public class EffectFactTests(Export export)
{
    private const int CooldownRecoveryBonus = 106;
    private const int InvictusSelfBuff = 2719;
    private const int EverlastingSpirit = 1510;
    private const int ForbiddenTechnique = 3140;
    private const int Massacre = 3211;
    private const int ThePhilosopher = 3189;

    private EffectDocument Effect(int id) => Assert.IsType<EffectDocument>(export.Store.All(EntityType.Effect, id)[0]);

    [Fact]
    public void An_attribute_based_duration_prints_its_share_at_each_rank()
    {
        var duration = Assert.Single(export.View.Facts(Effect(CooldownRecoveryBonus)), fact => fact.Label == "Duration");

        Assert.Equal("10% / 12% / 14% / 16% of WeaponAbilityCooldown", duration.Value);
    }

    [Theory]
    [InlineData(EverlastingSpirit, "50")]
    [InlineData(ForbiddenTechnique, "50")]
    [InlineData(Massacre, "100")]
    public void The_max_stacks_row_is_the_cap_of_the_stacks_the_value_is_for(int id, string stacks)
    {
        var facts = export.View.Facts(Effect(id)).Where(fact => fact.Label.Contains("Max Stacks", StringComparison.Ordinal)).ToArray();

        Assert.Equal(("Max Stacks", stacks), Assert.Single(facts.Select(fact => (fact.Label, fact.Value))));
    }

    [Fact]
    public void A_capped_attribute_prints_its_most()
    {
        var most = Assert.Single(export.View.Facts(Effect(ThePhilosopher)), fact => fact.Label == "Max Spirit");

        Assert.Equal("50%", most.Value);
    }

    [Fact]
    public void A_custom_calculation_prints_its_formula_on_the_modifier_line()
    {
        var modifier = Assert.Single(Effect(InvictusSelfBuff).Modifiers!);

        Assert.Equal("0.33334 × (Haste - 1) / Stacks", export.View.ModifierFormula(modifier));
    }
}
