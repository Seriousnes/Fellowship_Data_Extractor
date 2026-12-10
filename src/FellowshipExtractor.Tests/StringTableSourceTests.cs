using FellowshipExtractor.Extraction;

namespace FellowshipExtractor.Tests;

public sealed class StringTableSourceTests
{
    private const string ChallengeStrings = "ST_Challenges";
    private const string TopRated = "Challenge_Dungeon_TopRated_Title";
    private const string AbilityStrings = "ST_Abilities";
    private const string TricksterBuffDescription = "Abilities_Finesse_PowerIncreasedCritChance_BuffDescription";
    private const string BloodcrazeDescription = "Abilities_Talents_Gunde_Talent13_Description";
    private const string IronSpikesDescription = "Abilities_Trait_IncomingDamageToDefenceAndDamage_Description";
    private const string RemovedOnDeath = "stacks are no longer removed on death";
    private const int Bloodcraze = 761;

    [Fact]
    public void AStringTableEntryTheLocresLacksReadsItsSourceString()
    {
        _ = Export.Provider;

        Assert.Equal("Top Rated", StringTables.Find(ChallengeStrings, TopRated));
    }

    [Fact]
    public void EveryChallengeExtensionNamesADefinedChallenge()
    {
        var challenges = new ChallengeRewards(Export.Provider, [.. AssetRegistry.ReadAssets(Export.Provider)]);

        Assert.True(challenges.Challenges > 0);
    }

    [Fact]
    public void AQuotedMultilineSourceStringMatchesTheLocres()
    {
        var localized = LocalizedText.Read(Export.Provider, LocalizedText.DefaultCulture)
            .Where(entry => entry.Namespace == AbilityStrings)
            .ToDictionary(entry => entry.Key);

        var sources = StringTableSources.Read(Export.Provider)
            .Where(entry => entry.Namespace == AbilityStrings && localized.ContainsKey(entry.Key))
            .ToArray();

        var changed = sources
            .Where(entry => localized[entry.Key].SourceStringHash != entry.SourceStringHash)
            .Select(entry => entry.Key)
            .ToArray();

        Assert.Equal([TricksterBuffDescription, BloodcrazeDescription, IronSpikesDescription], changed);

        var unchanged = sources.ExceptBy(changed, entry => entry.Key).ToArray();

        Assert.Contains(unchanged, entry => entry.Text.Contains('\n'));
        Assert.All(unchanged, entry => Assert.Equal(localized[entry.Key].Text, entry.Text));
    }

    [Fact]
    public void AStringTableEntryWithAChangedSourceStringReadsItsSourceString()
    {
        var source = Assert.Single(
            StringTableSources.Read(Export.Provider),
            entry => entry.Namespace == AbilityStrings && entry.Key == BloodcrazeDescription);
        var localized = Assert.Single(
            LocalizedText.Read(Export.Provider, LocalizedText.DefaultCulture),
            entry => entry.Namespace == AbilityStrings && entry.Key == BloodcrazeDescription);

        Assert.Equal(StringTableSources.HashString(localized.Text), localized.SourceStringHash);
        Assert.NotEqual(localized.SourceStringHash, source.SourceStringHash);
        Assert.DoesNotContain(RemovedOnDeath, localized.Text);
        Assert.Contains(RemovedOnDeath, source.Text);

        Assert.Equal(source.Text, StringTables.Find(AbilityStrings, BloodcrazeDescription));

        var bloodcraze = Assert.Single(
            Export.Loaded.Documents,
            document => document.Type == EntityType.Talent && document.Id == Bloodcraze);

        Assert.Contains(RemovedOnDeath, bloodcraze.Body["description"]!.GetValue<string>());
    }
}
