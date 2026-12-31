using System.Text.Json.Nodes;

namespace FellowshipExtractor.Tests;

public sealed class ApplicationTagRequirementTests
{
    private const int Carnage = 3207;
    private const int Oathshatter = 3215;
    private const int GuardedVeteran = 2051;
    private const int DarkeningHearts = 3214;
    private const int CooldownReductionSmall = 1963;
    private const int CooldownReductionMedium = 1964;
    private const int TheSinister = 3182;
    private const int RelicCooldownReductionSmall = 1915;

    private const string Dead = "CharacterContext.Dead";

    private static JsonObject Effect(int id) =>
        Export.Loaded.Documents
            .Where(document => document.Type == EntityType.Effect && document.Id == id)
            .Select(document => document.Body)
            .FirstOrDefault()
        ?? throw new InvalidOperationException($"Effect {id} is not in the export. Either the id moved or the effect is gone.");

    private static string[] IgnoreTags(int id) =>
        [.. (Effect(id)["applicationIgnoreTags"]?.AsArray() ?? []).Select(tag => (string)tag!)];

    [Theory]
    [InlineData(Carnage)]
    [InlineData(Oathshatter)]
    [InlineData(GuardedVeteran)]
    public void A_proc_effect_has_the_tag_its_native_constructor_adds(int id)
    {
        Assert.Equal([Dead], IgnoreTags(id));
    }

    [Fact]
    public void An_empty_container_on_the_asset_overrides_the_native_tag()
    {
        Assert.Empty(IgnoreTags(DarkeningHearts));
    }

    [Theory]
    [InlineData(CooldownReductionSmall)]
    [InlineData(CooldownReductionMedium)]
    [InlineData(TheSinister)]
    public void An_effect_has_the_tags_its_component_states(int id)
    {
        Assert.Equal([Dead], IgnoreTags(id));
    }

    [Fact]
    public void An_effect_with_no_requirements_component_has_no_tags()
    {
        Assert.Empty(IgnoreTags(RelicCooldownReductionSmall));
    }

    [Fact]
    public void An_effect_name_two_classes_share_is_the_class_a_live_talent_grants()
    {
        var modifier = Assert.Single(Effect(GuardedVeteran)["modifiers"]!.AsArray())!;

        Assert.Equal("BlockChance", (string)modifier["attribute"]!);
        Assert.Equal(0.05, (double)modifier["value"]!);
    }
}
