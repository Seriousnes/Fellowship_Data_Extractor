using CUE4Parse.UE4.Assets.Exports;
using CUE4Parse.UE4.Assets.Exports.Engine;
using CUE4Parse.UE4.Assets.Objects;

using FellowshipExtractor.Extraction;

namespace FellowshipExtractor.Tests;

public sealed class ChallengeGroupTests
{
    private const string GroupTable = "fellowship/Content/Quests/DT_ChallengeGroups.DT_ChallengeGroups";
    private const string CollectionClass = "CRChallengesCollectionDefinition";
    private const string ChallengesField = "Challenges";
    private const string DisplayNameField = "DisplayName";
    private const string ChallengeSource = "Challenge";

    private static IReadOnlyDictionary<string, string?> Groups() =>
        Export.Provider.LoadPackageObject<UDataTable>(GroupTable).RowMap.Values.ToDictionary(
            row => PropertyWalk.GetString(row, ChallengeRewards.GroupField)!,
            row => PropertyWalk.GetText(row, ChallengeRewards.GroupNameField),
            StringComparer.OrdinalIgnoreCase);

    private static ILookup<string, string?> GroupsByChallengeName()
    {
        var groups = Groups();

        return AssetRegistry.ReadAssets(Export.Provider)
            .Where(asset => asset.AssetClass.Text == CollectionClass)
            .SelectMany(asset => Export.Provider.LoadPackage(AbilityPresentationIndex.PackagePath(asset.ObjectPath)).GetExports())
            .Where(export => export.ExportType == CollectionClass)
            .SelectMany(collection => PropertyWalk.Get(collection, ChallengesField)?.GenericValue is UScriptArray listed
                ? listed.Properties
                : [])
            .Select(challenge => challenge?.GenericValue)
            .OfType<FScriptStruct>()
            .Select(challenge => challenge.StructType)
            .OfType<IPropertyHolder>()
            .Where(challenge => PropertyWalk.GetText(challenge, DisplayNameField) is { Length: > 0 })
            .ToLookup(
                challenge => PropertyWalk.GetText(challenge, DisplayNameField)!,
                challenge => PropertyWalk.GetString(challenge, ChallengeRewards.GroupField) is { } group ? groups[group] : null,
                StringComparer.Ordinal);
    }

    private static IEnumerable<(int Item, string Name, string? Category)> ChallengeSources() =>
        Export.Loaded.Documents
            .Where(document => document.Type == EntityType.Item)
            .SelectMany(document => (document.Body["sources"]?.AsArray() ?? [])
                .Where(source => source!["kind"]!.GetValue<string>() == ChallengeSource)
                .Select(source => (
                    document.Id,
                    source!["name"]!.GetValue<string>(),
                    source["category"]?.GetValue<string>())));

    [Fact]
    public void EveryGroupRowHasADisplayName() =>
        Assert.All(Groups(), group => Assert.False(string.IsNullOrWhiteSpace(group.Value), $"{group.Key} has no DisplayName."));

    [Fact]
    public void EveryChallengeSourceHasTheDisplayNameOfItsGroup()
    {
        var expected = GroupsByChallengeName();
        var sources = ChallengeSources().ToArray();

        Assert.NotEmpty(sources);
        Assert.All(sources, source =>
        {
            Assert.True(expected.Contains(source.Name), $"No challenge is named {source.Name}.");
            Assert.Contains(source.Category, expected[source.Name]);
        });
    }

    [Theory]
    [InlineData(5815, "Life Support", "Adventure Progression")]
    [InlineData(5980, "Hero Mastery", "Hero Progression")]
    [InlineData(5984, "A Weapon Worthy of a Hero", "Adventure Progression")]
    public void AChallengeSourceHasItsCategory(int item, string challenge, string category)
    {
        var sources = ChallengeSources().Where(source => source.Item == item && source.Name == challenge).ToArray();

        Assert.NotEmpty(sources);
        Assert.All(sources, source => Assert.Equal(category, source.Category));
    }
}
