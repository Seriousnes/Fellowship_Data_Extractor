using System.Text.Json.Nodes;

using FellowshipExtractor.Extraction;

namespace FellowshipExtractor.Tests;

public sealed class TokenMagnitudeTests
{
    private static JsonObject Placeholder(EntityType type, int id, string token) =>
        Export.Loaded.Documents.First(row => row.Type == type && row.Id == id)
            .Body["placeholders"]!.AsArray()
            .Single(placeholder => placeholder!["key"]!.GetValue<string>() == token)!
            .AsObject();

    private static double Constant(string row) =>
        new ConstantsTable(Export.Provider).Lookup(row).Record!.Value.Value!.Value;

    [Theory]
    [InlineData(1510, "percentage", 0.005)]
    [InlineData(1570, "dogeChance", 0.15)]
    [InlineData(1869, "value", 0.3)]
    [InlineData(2873, "Duration", 4)]
    [InlineData(2904, "DamageScale", 1.2)]
    [InlineData(2904, "ConduitDamageScale", 1.25)]
    [InlineData(3218, "DamageScale", 1.075)]
    [InlineData(3329, "slow", 0.7)]
    [InlineData(3339, "x", 5)]
    public void AnEffectTokenHasTheMagnitudeOfItsSource(int effect, string token, double value) =>
        Assert.Equal(value, Placeholder(EntityType.Effect, effect, token)["value"]!.GetValue<double>());

    [Theory]
    [InlineData(1570, "dogeChance", "Meiko.DurationalAoeDamageBuff.DodgeChanceIncrease")]
    [InlineData(1510, "percentage", "Meiko.InstantSelfDefensive.Talent.DamageReductionLessHeal.DamageMultiplierPerStack")]
    public void AnEffectTokenFollowsTheRowOfItsSource(int effect, string token, string row) =>
        Assert.Equal(Constant(row), Placeholder(EntityType.Effect, effect, token)["value"]!.GetValue<double>());

    [Theory]
    [InlineData(2843, "DamageScale", "ModDescMultiplyCompound")]
    [InlineData(2958, "Haste", "ModDescMultiplyAdditive")]
    [InlineData(671, "Haste", "ModDescAddBase")]
    public void ATokenWithAModifierDescriptorNamesThePrintFormatOfTheModifiersOp(int effect, string token, string descriptor)
    {
        Assert.Equal(descriptor, Placeholder(EntityType.Effect, effect, token)["modDescriptor"]!.GetValue<string>());
        Assert.Contains(descriptor + "Positive", Export.Loaded.Settings.PrintFormats.Keys);
        Assert.Contains(descriptor + "Negative", Export.Loaded.Settings.PrintFormats.Keys);
    }

    [Fact]
    public void ARankedTokenHasEveryRank() =>
        Assert.Equal(
            [0.025, 0.04, 0.064, 0.1],
            Placeholder(EntityType.Effect, 3181, "value")["ranks"]!.AsArray().Select(rank => rank!.GetValue<double>()));

    [Fact]
    public void ATokenAHeroMapAnswersHasAValueForEachHero()
    {
        var byHero = Placeholder(EntityType.Effect, 2857, "increase")["valueByHero"]!.AsObject();

        Assert.Equal(Export.Loaded.Settings.Heroes.Select(hero => hero.Name).Order(StringComparer.Ordinal), byHero.Select(hero => hero.Key).Order(StringComparer.Ordinal));
        Assert.Equal(0.06, byHero["Aeona"]!.GetValue<double>());
    }

    [Fact]
    public void AnEffectNamingAnAbilityHasTheAbilitysName() =>
        Assert.Equal("Sanguine Maelstrom", Placeholder(EntityType.Effect, 3072, "AbilityName")["text"]!.GetValue<string>());

    [Fact]
    public void AnEffectWithItsTraitsTextHasTheTraitsDescription()
    {
        var body = Export.Loaded.Documents.First(row => row.Type == EntityType.Effect && row.Id == 2108).Body;

        Assert.Contains("{PPM}", body["description"]!.GetValue<string>());
        Assert.Equal(1.5, Placeholder(EntityType.Effect, 2108, "PPM")["value"]!.GetValue<double>());
    }

    [Fact]
    public void APercentOfAnAttributeHasTheShareAtEachRank() =>
        Assert.Equal("5% / 8% / 12.5% / 20% of Spirit", Placeholder(EntityType.Effect, 3189, "increase")["text"]!.GetValue<string>());

    [Fact]
    public void AnEffectHasTheMostOfTheAttributeItsTextMultiplies()
    {
        var caps = Export.Loaded.Documents.First(row => row.Type == EntityType.Effect && row.Id == 3189).Body["attributeCaps"]!.AsArray();
        var cap = Assert.Single(caps)!;

        Assert.Equal("Spirit", cap["attribute"]!.GetValue<string>());
        Assert.Equal([Constant("Finesse.CurrentSpiritToBuff.SpiritThreshold")], cap["values"]!.AsArray().Select(value => value!.GetValue<double>()));
    }

    /// <summary>
    /// The return of a calculation class is the number of its token. Effect 3218 names the effect of 3219. A duration is
    /// the one row of 3219, and the class returns the set-by-caller <c>DamageScale</c> of 3219.
    /// </summary>
    [Fact]
    public void ATokenOfACalculationClassHasNoRowOfTheEffectItNames()
    {
        var scale = Placeholder(EntityType.Effect, 3218, "DamageScale");

        Assert.Null(scale["constants"]);
        Assert.Equal(1 + Constant("Gunde.HeavyMeleeDotBoost.Talent.IncreasedDamageOnSelf.DamageScale"), scale["value"]!.GetValue<double>(), 10);
        Assert.Equal(Placeholder(EntityType.Effect, 3219, "DamageScale")["value"]!.GetValue<double>(), scale["value"]!.GetValue<double>());
    }

    [Fact]
    public void APercentMagnitudeHasAValueAndNoAttribute()
    {
        var damage = Placeholder(EntityType.LegendaryPower, 447, "damage");

        Assert.Equal(0.35, damage["value"]!.GetValue<double>());
        Assert.Null(damage["attribute"]);
        Assert.Null(damage["coefficient"]);
    }

    [Theory]
    [InlineData(23, "HasteValue", 0.2, null)]
    [InlineData(29, "interuptDamage", 0.5, "reduction")]
    [InlineData(35, "abilityCooldown", 0.9, "reduction")]
    [InlineData(35, "spiritReduction", 1.25, null)]
    [InlineData(35, "duration", 90, null)]
    public void ADungeonAffixTokenHasAValue(int affix, string token, double value, string? format)
    {
        var placeholder = Placeholder(EntityType.DungeonAffix, affix, token);

        Assert.Equal(value, placeholder["value"]!.GetValue<double>());
        Assert.Equal(format, placeholder["format"]?.GetValue<string>());
    }

    [Fact]
    public void ACustomizationItemsDescriptionHasItsArguments()
    {
        Assert.All(
            Export.Loaded.Documents.Where(row => row.Type == EntityType.Item),
            row => Assert.DoesNotContain("{heroName}", row.Body["description"]?.GetValue<string>() ?? string.Empty));
    }

    [Fact]
    public void EveryDescriptionTokenPrints()
    {
        var unprinted = Export.Loaded.Documents
            .Where(row => row.Body["description"] is not null && row.Body["descriptionsByHero"] is null)
            .SelectMany(row => DescriptionTokens.Tokens(row.Body["description"]!.GetValue<string>())
                .Where(token => !Prints(row.Body, token))
                .Select(token => $"{row.Type} {row.Id} {{{token}}}"))
            .ToArray();

        Assert.True(unprinted.Length == 0, string.Join('\n', unprinted));
    }

    private static bool Prints(JsonObject body, string token)
    {
        var placeholder = new[] { "placeholders", "overflowPlaceholders" }
            .SelectMany(field => body[field]?.AsArray() ?? [])
            .Select(held => held!.AsObject())
            .FirstOrDefault(held => held["key"]!.GetValue<string>() == token);

        return placeholder is not null &&
            (placeholder["fromOwnConstants"]?.GetValue<bool>() is true ||
             new[] { "value", "coefficient", "text", "valueByHero" }.Any(field => placeholder[field] is not null));
    }
}
