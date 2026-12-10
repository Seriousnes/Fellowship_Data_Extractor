using System.Text.Json.Nodes;

using CUE4Parse.UE4.Assets.Exports;
using CUE4Parse.UE4.Assets.Exports.Engine;
using CUE4Parse.UE4.Assets.Objects;

using FellowshipExtractor.Extraction;

namespace FellowshipExtractor.Tests;

public sealed class AffixTokenTests
{
    private const string ModifierTable = "fellowship/Content/Modifiers/DT_ModifierInfo.DT_ModifierInfo";
    private const string AttributeCalculationType = "::AttributeCalculation";
    private const string ModifierIdField = "ModifierID";
    private const string DynamicDescriptionField = "DynamicDescription";
    private const string TokensField = "Tokens";
    private const string TokenNameField = "TokenName";
    private const string TypeField = "Type";
    private const string ObjectField = "Object";
    private const string AttributeField = "Attribute";
    private const string AttributeNameField = "AttributeName";
    private const string ModifiersField = "Modifiers";
    private const string MagnitudeField = "ModifierMagnitude";
    private const string ScalableFloatField = "ScalableFloatMagnitude";
    private const string CurveField = "Curve";
    private const string RowNameField = "RowName";
    private const string DefaultObjectPrefix = "Default__";

    private sealed record Token(int Affix, string Name, string Attribute, IReadOnlyList<IPropertyHolder> Modifiers);

    private static IEnumerable<IPropertyHolder> Structs(IPropertyHolder holder, string field) =>
        PropertyWalk.Get(holder, field)?.GenericValue is UScriptArray entries
            ? entries.Properties
                .Select(entry => entry?.GenericValue)
                .OfType<FScriptStruct>()
                .Select(entry => entry.StructType)
                .OfType<IPropertyHolder>()
            : [];

    private static string? Attribute(IPropertyHolder holder) =>
        PropertyWalk.GetStruct(holder, AttributeField) is { } attribute &&
        PropertyWalk.GetString(attribute, AttributeNameField) is { Length: > 0 } name
            ? name
            : null;

    private static string? Row(IPropertyHolder modifier) =>
        PropertyWalk.GetStruct(modifier, MagnitudeField) is { } magnitude &&
        PropertyWalk.GetStruct(magnitude, ScalableFloatField) is { } scalable &&
        PropertyWalk.GetStruct(scalable, CurveField) is { } curve
            ? PropertyWalk.GetString(curve, RowNameField)
            : null;

    private static IReadOnlyList<Token> Tokens()
    {
        var ids = CsvTables.Current([.. CsvTables.ReadTags(Export.Provider)])
            .Where(tag => tag.Table == ModifierInfo.Table)
            .ToDictionary(tag => tag.Name, tag => tag.NetId, StringComparer.OrdinalIgnoreCase);

        var read = new List<Token>();

        foreach (var row in Export.Provider.LoadPackageObject<UDataTable>(ModifierTable).RowMap.Values)
        {
            if (PropertyWalk.GetString(row, ModifierIdField) is not { } tag || !ids.TryGetValue(tag, out var affix)) continue;
            if (PropertyWalk.GetStruct(row, DynamicDescriptionField) is not { } dynamic) continue;

            foreach (var token in Structs(dynamic, TokensField))
            {
                if (PropertyWalk.AsString(PropertyWalk.Get(token, TypeField)?.GenericValue) is not { } type ||
                    !type.EndsWith(AttributeCalculationType, StringComparison.Ordinal))
                {
                    continue;
                }

                if (Attribute(token) is not { } attribute) continue;
                if (PropertyWalk.GetString(token, ObjectField) is not { Length: > 0 } effectPath) continue;

                var effect = Export.Provider.LoadPackage(AbilityPresentationIndex.PackagePath(effectPath)).GetExports()
                    .First(export => export.Name.StartsWith(DefaultObjectPrefix, StringComparison.Ordinal));

                read.Add(new Token(
                    affix,
                    PropertyWalk.GetString(token, TokenNameField)!,
                    attribute,
                    [.. Structs(effect, ModifiersField).Where(modifier => Attribute(modifier) == attribute)]));
            }
        }

        return read;
    }

    private static JsonObject Placeholder(int affix, string token) =>
        Export.Loaded.Documents
            .Single(document => document.Type == EntityType.DungeonAffix && document.Id == affix)
            .Body["placeholders"]!.AsArray()
            .Single(placeholder => placeholder!["key"]!.GetValue<string>().Equals(token, StringComparison.OrdinalIgnoreCase))!
            .AsObject();

    [Fact]
    public void TheEffectOfADungeonAffixTokenOnAnAttributeHasOneModifierOnThatAttribute()
    {
        var tokens = Tokens();

        Assert.NotEmpty(tokens);
        Assert.All(tokens, token => Assert.Single(token.Modifiers));
    }

    [Fact]
    public void ADungeonAffixTokenOnAnAttributeHasThatAttributeAndTheRowOfItsModifier()
    {
        var tokens = Tokens();

        Assert.NotEmpty(tokens);
        Assert.All(tokens, token =>
        {
            var placeholder = Placeholder(token.Affix, token.Name);

            Assert.Equal([token.Attribute], placeholder["scalesOff"]!.AsArray().Select(attribute => attribute!.GetValue<string>()));
            Assert.Equal(
                token.Modifiers.Select(Row).OfType<string>().Order(StringComparer.Ordinal),
                (placeholder["constants"]?.AsObject().Select(constant => constant.Key) ?? []).Order(StringComparer.Ordinal));
        });
    }

    [Theory]
    [InlineData(35, "abilityCooldown", "CooldownRecovery", "Warpstones.Debuff.CooldownRecoveryMultiplier", 0.9)]
    [InlineData(35, "spiritReduction", "SpiritRegenPeriod", "Warpstones.Debuff.SpiritRegenPeriodMultiplier", 1.25)]
    public void ADungeonAffixTokenHasTheConstantOfTheModifierOnItsAttribute(
        int affix, string token, string attribute, string row, double value)
    {
        var placeholder = Placeholder(affix, token);
        var constant = Assert.Single(placeholder["constants"]!.AsObject());

        Assert.Equal([attribute], placeholder["scalesOff"]!.AsArray().Select(scaled => scaled!.GetValue<string>()));
        Assert.Equal(row, constant.Key);
        Assert.Equal(value, constant.Value!.GetValue<double>());
    }

    [Theory]
    [InlineData(35, "duration", "Warpstones.Cooldown", 90)]
    public void ADungeonAffixTokenWithNoAttributeHasTheRowOfItsEffect(int affix, string token, string row, double value)
    {
        var placeholder = Placeholder(affix, token);
        var constant = Assert.Single(placeholder["constants"]!.AsObject());

        Assert.Null(placeholder["scalesOff"]);
        Assert.Equal(row, constant.Key);
        Assert.Equal(value, constant.Value!.GetValue<double>());
    }
}
