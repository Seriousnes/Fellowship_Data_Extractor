namespace Fellowship.Codex.Tests;

[Collection(Corpus.Name)]
public class PlaceholderReadingTests(Export export)
{
    private readonly IPlaceholderService Readings =
        new PlaceholderService(export.Store, new RichTextService(export.Store.Settings.TextStyles));

    private Substitution Read(Placeholder placeholder) =>
        Readings.Reading(placeholder, new TooltipQuery(), null);

    [Fact]
    public void A_multiplying_constant_reads_as_the_increase_it_grants()
    {
        Assert.Equal("35%", Read(new Placeholder { Value = 1.35, Percent = true, Multiplies = true }).Text);
        Assert.Equal("15%", Read(new Placeholder { Value = 1.15, Percent = true, Multiplies = true }).Text);
    }

    [Fact]
    public void A_share_that_multiplies_nothing_still_reads_as_the_whole_of_itself()
    {
        Assert.Equal("30%", Read(new Placeholder { Value = 0.3, Percent = true }).Text);
        Assert.Equal("275%", Read(new Placeholder { Value = 2.75, Percent = true }).Text);
        Assert.Equal("28%", Read(new Placeholder { Value = 0.28, Percent = true }).Text);
    }

    [Fact]
    public void A_delta_constant_reads_as_the_signed_excess_it_carries_over_1()
    {
        Assert.Equal("+2%", Read(new Placeholder { Value = 1.02, Format = "delta" }).Text);
        Assert.Equal("+5%", Read(new Placeholder { Value = 1.05, Format = "delta" }).Text);
        Assert.Equal("+0.6%", Read(new Placeholder { Value = 1.006, Format = "delta" }).Text);
    }

    [Fact]
    public void A_per_rank_value_reads_at_the_equipped_rank_or_one_item_at_the_queried_level()
    {
        var perRank = new Placeholder { Value = 1, PerRank = true };

        Assert.Equal("10", Readings.Reading(perRank, new TooltipQuery { EquippedTier = 10 }, null).Text);
        Assert.Equal("5", Readings.Reading(perRank, new TooltipQuery { ItemLevel = 200 }, null).Text);
    }

    [Theory]
    [InlineData("ModDescMultiplyAdditive", 1.2, true, null, "20% increased")]
    [InlineData("ModDescMultiplyAdditive", 0.85, true, "reduction", "15% reduced")]
    [InlineData("ModDescMultiplyCompound", 1.05, true, null, "5% more")]
    [InlineData("ModDescMultiplyCompound", 0.01, true, "reduction", "99% less")]
    [InlineData("ModDescAddBase", 0.006, null, null, "+0.6%")]
    public void A_modifier_with_a_descriptor_reads_in_its_print_format(
        string descriptor, double value, bool? multiplies, string? format, string expected)
    {
        Assert.Equal(expected, Read(new Placeholder
        {
            Value = value, Percent = true, Multiplies = multiplies, Format = format, ModDescriptor = descriptor,
        }).Text);
    }

    [Fact]
    public void A_ranked_value_reads_at_every_rank()
    {
        Assert.Equal(
            "2.5% / 4% / 6.4% / 10%",
            Read(new Placeholder { Value = 0.025, Ranks = [0.025, 0.04, 0.064, 0.1], Percent = true }).Text);
    }

    [Fact]
    public void A_value_by_hero_reads_for_the_hero_or_as_the_range_across_them()
    {
        var heroes = export.Store.Settings.Heroes;
        var placeholder = new Placeholder
        {
            Percent = true,
            ValueByHero = new Dictionary<string, double> { [heroes[0].Name] = 0.06, [heroes[1].Name] = 0.15 },
        };

        Assert.Equal("6% - 15%", Read(placeholder).Text);
        Assert.Equal("15%", Readings.Reading(placeholder, new TooltipQuery(), heroes[1]).Text);
    }

    [Fact]
    public void A_multiplier_without_a_percent_reads_whole()
    {
        Assert.Equal("1.25", Read(new Placeholder { Value = 1.25, Multiplies = true }).Text);
    }

    [Fact]
    public void A_delta_constant_below_1_reads_as_the_reduction_it_carries()
    {
        Assert.Equal("-8%", Read(new Placeholder { Value = 0.92, Format = "delta" }).Text);
    }

    [Fact]
    public void Gem_augmentation_332_reads_the_crit_chance_it_grants_rather_than_its_multiplier()
    {
        var instinct = Assert.Single(export.Store.All(EntityType.GemAbility, 332));
        var token = Assert.Single(CodexView.PlaceholdersOf(instinct));

        Assert.Equal("+2%", Read(token).Text);
    }

    [Fact]
    public void The_substitutions_panel_reads_the_same_grant_gem_augmentation_332_speaks()
    {
        var instinct = Assert.Single(export.Store.All(EntityType.GemAbility, 332));

        Assert.Equal("+2%", Assert.Single(export.View.Substitutions(instinct)).Reading);
    }

    [Fact]
    public void Augmentation_power_684_reads_the_armor_it_adds_rather_than_the_armor_it_leaves()
    {
        var oak = Assert.Single(export.Store.All(EntityType.ProtectiveEnchant, 62));
        var token = Assert.Single(CodexView.PlaceholdersOf(oak));

        Assert.Equal("25%", Read(token).Text);
    }

    [Fact]
    public void The_substitutions_panel_reads_the_same_increase_the_sentence_does()
    {
        var oak = Assert.Single(export.Store.All(EntityType.ProtectiveEnchant, 62));

        Assert.Equal("25%", Assert.Single(export.View.Substitutions(oak)).Reading);
    }
}
