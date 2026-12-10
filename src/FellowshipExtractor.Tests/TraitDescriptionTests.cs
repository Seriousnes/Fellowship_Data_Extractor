using System.Text.Json.Nodes;

using CUE4Parse.UE4.Assets.Exports;
using CUE4Parse.UE4.Assets.Exports.Engine;
using CUE4Parse.UE4.Assets.Objects;

using FellowshipExtractor.Extraction;

namespace FellowshipExtractor.Tests;

public sealed class TraitDescriptionTests
{
    private const string AmethystSplinters = "ItemTrait.ID.GemDotHotOnCrit";
    private const string TheBeetle = "ItemTrait.ID.BigBlowMitigation";
    private const string ProtectiveEnchantCategory = "ItemTrait.TraitCategory.Necklace";
    private const string TagField = "TraidID";
    private const string CategoryField = "TraitTags";
    private const string MaxRankField = "MaxTraitRank";
    private const string DisplayNameField = "DisplayName";
    private const string DescriptionField = "Description";
    private const string AugmentationField = "Augmentation";
    private const string NameFromAugmentationField = "UseNameAndDescriptionFromAugmentation";
    private const string TextField = "Text";
    private const string TokensField = "Tokens";
    private const string TokenNameField = "TokenName";

    private static readonly Lazy<ConstantsTable> Constants = new(() => new ConstantsTable(Export.Provider));

    private static readonly Lazy<IReadOnlyDictionary<string, FStructFallback>> Rows = new(() =>
        TableFinder.ByRowStructure(AssetRegistry.ReadAssets(Export.Provider), AugmentationRows.RowStructure)
            .Select(path => Export.Provider.LoadPackageObject<UDataTable>(AbilityPresentationIndex.PackagePath(path)))
            .SelectMany(table => table.RowMap.Values)
            .Where(row => PropertyWalk.GetString(row, TagField) is not null)
            .ToDictionary(row => PropertyWalk.GetString(row, TagField)!, StringComparer.OrdinalIgnoreCase));

    private static readonly Lazy<IReadOnlyDictionary<string, int>> Ids = new(() =>
        CsvTables.Current([.. CsvTables.ReadTags(Export.Provider)])
            .Where(tag => tag.Table == AugmentationRows.Table)
            .ToDictionary(tag => tag.Name, tag => tag.NetId, StringComparer.OrdinalIgnoreCase));

    private static int? MaxRank(FStructFallback row) =>
        PropertyWalk.AsOrdinal(PropertyWalk.Get(row, MaxRankField)?.GenericValue);

    private static bool NamedByAugmentation(FStructFallback row) =>
        PropertyWalk.Get(row, NameFromAugmentationField)?.GenericValue is true;

    private static TraitDescription? Read(string tag) =>
        TraitDescriptions.Of(tag, Rows.Value[tag], MaxRank(Rows.Value[tag]), Constants.Value);

    private static JsonObject Document(string tag)
    {
        var category = PropertyWalk.GetString(Rows.Value[tag], CategoryField);
        var type = category is null ? EntityType.ItemTrait : AugmentationTypes.ByCategory[category];

        return Export.Loaded.Documents.Single(document => document.Type == type && document.Id == Ids.Value[tag]).Body;
    }

    private static IEnumerable<IPropertyHolder> Tokens(FStructFallback row) =>
        PropertyWalk.Get(PropertyWalk.GetStruct(row, TraitDescriptions.Field)!, TokensField)?.GenericValue is UScriptArray tokens
            ? tokens.Properties
                .Select(token => token?.GenericValue)
                .OfType<FScriptStruct>()
                .Select(token => token.StructType)
                .OfType<IPropertyHolder>()
            : [];

    [Fact]
    public void AmethystSplintersHasItsTextInItsDynamicDescriptionAndItsDocumentHasTheValueAtEveryRank()
    {
        var row = Rows.Value[AmethystSplinters];

        Assert.Null(PropertyWalk.GetText(row, DescriptionField));

        var read = Read(AmethystSplinters)!;

        Assert.Contains("you deal an additional 4% / 6% / 8% / 11% of that damage", read.Text);
        Assert.Contains("healed for an additional 4% / 6% / 8% / 11% of that amount", read.Text);
        Assert.Equal(8, read.Placeholders!["DotDuration"].Value);
        Assert.All(read.Runs!, run =>
        {
            Assert.Equal(new double?[] { 0.04, 0.06, 0.08, 0.11 }, run.Values);
            Assert.Equal(new[] { "4%", "6%", "8%", "11%" }, run.Printed);
            Assert.Equal("raw", run.Transform);
        });

        var document = Document(AmethystSplinters);

        Assert.Equal(read.Text, document["description"]!.GetValue<string>());
        Assert.Equal(
            read.Runs!.Select(run => (run.Key, run.Literal)),
            document["rankRuns"]!.AsArray().Select(run => (run!["key"]?.GetValue<string>(), run["literal"]!.GetValue<string>())));
    }

    [Fact]
    public void EveryShowAllLevelsTokenOfARankedTraitIsARankRunWithAValueAtEachRank()
    {
        var read = 0;

        foreach (var (tag, row) in Rows.Value)
        {
            if (NamedByAugmentation(row)) continue;

            var description = Read(tag);
            var text = PropertyWalk.GetText(PropertyWalk.GetStruct(row, TraitDescriptions.Field)!, TextField);

            Assert.Equal(text is null, description is null);
            if (description is null) continue;

            read++;

            var ranks = MaxRank(row) ?? 1;
            var everyRank = Tokens(row)
                .Where(token => PropertyWalk.Get(token, TraitDescriptions.AllLevelsField)?.GenericValue is true)
                .Select(token => PropertyWalk.GetString(token, TokenNameField)!)
                .Where(name => text!.Contains($"{{{name}}}", StringComparison.OrdinalIgnoreCase))
                .ToArray();

            Assert.Equal(ranks > 1 ? everyRank.Length : 0, description.Runs?.Count ?? 0);
            Assert.All(description.Runs ?? [], run =>
            {
                Assert.Equal(ranks, run.Printed.Count);
                Assert.Equal(string.Join(TraitDescriptions.RankSeparator, run.Printed), run.Literal);
                Assert.Contains(run.Literal, description.Text);
                Assert.NotNull(run.Key);
            });
            Assert.All(description.Placeholders ?? new Dictionary<string, Placeholder>(), placeholder =>
            {
                Assert.Contains($"{{{placeholder.Key}}}", description.Text, StringComparison.OrdinalIgnoreCase);
                Assert.NotNull(placeholder.Value.Value);
            });
            Assert.DoesNotContain(everyRank, name => ranks > 1 && description.Text.Contains($"{{{name}}}", StringComparison.OrdinalIgnoreCase));
        }

        Assert.Equal(Rows.Value.Values.Count(row => !NamedByAugmentation(row)), read);
    }

    [Fact]
    public void TheBeetleHasOneRankAndPrintsItsValuesAtRankOne()
    {
        Assert.Equal(1, MaxRank(Rows.Value[TheBeetle]));

        var read = Read(TheBeetle)!;

        Assert.Null(read.Runs);
        Assert.Equal(0.25, read.Placeholders!["DamageReduction"].Value);
        Assert.True(read.Placeholders["DamageReduction"].Percent);
        Assert.Equal(20, read.Placeholders["Cooldown"].Value);
        Assert.Equal(0.4, read.Placeholders["HealthFraction"].Value);

        var document = Document(TheBeetle);

        Assert.Equal(read.Text, document["description"]!.GetValue<string>());
        Assert.Equal(
            read.Placeholders.ToDictionary(placeholder => placeholder.Key, placeholder => placeholder.Value.Value),
            document["placeholders"]!.AsArray().ToDictionary(
                placeholder => placeholder!["key"]!.GetValue<string>(),
                placeholder => (double?)placeholder!["value"]!.GetValue<double>()));
    }

    [Fact]
    public void AProtectiveEnchantRowWithNoDisplayNameHasTheNameAndDescriptionOfItsAugmentation()
    {
        var named = Rows.Value
            .Where(entry => NamedByAugmentation(entry.Value) &&
                            PropertyWalk.GetString(entry.Value, CategoryField) == ProtectiveEnchantCategory)
            .ToArray();

        Assert.NotEmpty(named);

        foreach (var (tag, row) in named)
        {
            Assert.Null(PropertyWalk.GetString(row, DisplayNameField));
            Assert.Null(Read(tag));

            var augmentation = Export.Provider.LoadPackageObject<UObject>(
                AbilityPresentationIndex.PackagePath(PropertyWalk.GetString(row, AugmentationField)!));
            var display = Display.From(null, augmentation);
            var document = Document(tag);

            Assert.NotNull(display.Name);
            Assert.Equal(display.Name, document["name"]!.GetValue<string>());
            Assert.Equal(display.Description, document["description"]!.GetValue<string>());
        }

        Assert.Equal(
            Rows.Value.Values.Count(row => PropertyWalk.GetString(row, CategoryField) == ProtectiveEnchantCategory),
            Export.Loaded.Documents.Count(document => document.Type == EntityType.ProtectiveEnchant));
    }

    [Fact]
    public void ADescriptionWithItsRanksWrittenOutBindsTheSameRunAsBefore()
    {
        const string description =
            "you deal an additional <rt.effect>4%</> / <rt.effect>6%</> / <rt.effect>8%</> / <rt.effect>11%</> of that damage";

        var run = Assert.Single(RankRuns.For(description, [.. Constants.Value.AllUnder("Trait.GemDotHotOnCrit")])!);

        Assert.Equal(
            new[] { "<rt.effect>4%</>", "<rt.effect>6%</>", "<rt.effect>8%</>", "<rt.effect>11%</>" }, run.Printed);
        Assert.Equal(new double?[] { 0.04, 0.06, 0.08, 0.11 }, run.Values);
        Assert.Equal("raw", run.Transform);
        Assert.StartsWith("Trait.GemDotHotOnCrit.", run.Key);
    }
}
