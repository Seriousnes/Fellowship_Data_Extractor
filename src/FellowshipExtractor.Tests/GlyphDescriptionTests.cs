using System.Text.Json.Nodes;

using CUE4Parse.UE4.Assets.Exports;
using CUE4Parse.UE4.Assets.Objects;

using FellowshipExtractor.Extraction;

namespace FellowshipExtractor.Tests;

public sealed class GlyphDescriptionTests
{
    private const string TokensField = "Tokens";
    private const string TokenNameField = "TokenName";
    private const string MagnitudeField = "Magnitude";
    private const string ScalableFloatField = "ScalableFloatMagnitude";
    private const string CurveField = "Curve";
    private const string RowNameField = "RowName";
    private const string TheTrickster = "CAA_Finesse_PowerToIncreasedCritChance";

    private static readonly Lazy<ConstantsTable> Constants = new(() => new ConstantsTable(Export.Provider));

    private static readonly Lazy<IReadOnlyDictionary<int, string>> Augmentations = new(() =>
        CsvTables.Current([.. CsvTables.ReadTags(Export.Provider)])
            .Where(tag => tag.Table == TalentTrees.AugmentationTable)
            .ToDictionary(tag => tag.NetId, tag => tag.Name));

    private static IEnumerable<(JsonObject Document, string Asset)> Glyphs() =>
        Export.Loaded.Documents
            .Where(document => document.Type == EntityType.Glyph)
            .Select(document => (document.Body, Augmentations.Value[document.Id]));

    private static IEnumerable<IPropertyHolder> Tokens(string asset)
    {
        var path = AssetRegistry.ReadAssets(Export.Provider)
            .Single(entry => entry.AssetClass.Text == TalentTrees.AugmentationTable && entry.AssetName.Text == asset)
            .ObjectPath;

        var augmentation = Export.Provider.LoadPackage(AbilityPresentationIndex.PackagePath(path)).GetExports()
            .Single(export => export.Name == asset);

        return PropertyWalk.GetStruct(augmentation, TraitDescriptions.Field) is { } dynamic &&
               PropertyWalk.Get(dynamic, TokensField)?.GenericValue is UScriptArray tokens
            ? tokens.Properties
                .Select(token => token?.GenericValue)
                .OfType<FScriptStruct>()
                .Select(token => token.StructType)
                .OfType<IPropertyHolder>()
            : [];
    }

    private static string? Row(IPropertyHolder token) =>
        PropertyWalk.GetStruct(token, MagnitudeField) is { } magnitude &&
        PropertyWalk.GetStruct(magnitude, ScalableFloatField) is { } scalable &&
        PropertyWalk.GetStruct(scalable, CurveField) is { } curve
            ? PropertyWalk.GetString(curve, RowNameField)
            : null;

    private static JsonNode Placeholder(JsonObject document, string token) =>
        document["placeholders"]!.AsArray().Single(placeholder =>
            placeholder!["key"]!.GetValue<string>().Equals(token, StringComparison.OrdinalIgnoreCase))!;

    [Fact]
    public void EveryShowAllLevelsTokenOfAGlyphHasTheValueOfItsRowAtEveryRank()
    {
        var ranked = 0;

        foreach (var (document, asset) in Glyphs())
        {
            foreach (var token in Tokens(asset))
            {
                if (PropertyWalk.Get(token, TraitDescriptions.AllLevelsField)?.GenericValue is not true) continue;

                var name = PropertyWalk.GetString(token, TokenNameField)!;
                var values = Constants.Value.Lookup(Row(token)).Record!.Value.Values;
                var placeholder = Placeholder(document, name);

                Assert.Equal(document["maxRank"]!.GetValue<int>(), values.Length);
                Assert.Equal(values[0], placeholder["value"]!.GetValue<double>());

                if (values.Distinct().Count() == 1) continue;

                Assert.Equal(values, placeholder["ranks"]!.AsArray().Select(rank => (double?)rank!.GetValue<double>()));
                ranked++;
            }
        }

        Assert.NotEqual(0, ranked);
    }

    [Fact]
    public void TheTricksterStatesItsCriticalStrikeChanceAtEachOfItsFourRanks()
    {
        var document = Glyphs().Single(glyph => glyph.Asset == TheTrickster).Document;
        var chance = Placeholder(document, "CritChance");

        Assert.Equal([0.025, 0.04, 0.064, 0.1], chance["ranks"]!.AsArray().Select(rank => rank!.GetValue<double>()));
        Assert.True(chance["percent"]!.GetValue<bool>());
        Assert.Equal(4, Placeholder(document, "BuffDuration")["value"]!.GetValue<double>());
    }
}
