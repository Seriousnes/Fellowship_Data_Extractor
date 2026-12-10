using System.Text.Json.Nodes;

using CUE4Parse.UE4.Assets.Exports;
using CUE4Parse.UE4.Assets.Objects;

using FellowshipExtractor.Extraction;

namespace FellowshipExtractor.Tests;

public sealed class CalculationClassTokenTests
{
    private const string CalculationClassType = "::ModMagnitudeCalc";
    private const string EffectTable = "GameplayEffect";
    private const string SpiritedVortexBuff = "GE_Meiko_DurationalAoeDamageBuff_BuffIcon";
    private const string DynamicDescriptionField = "DynamicDescription";
    private const string TokensField = "Tokens";
    private const string TokenNameField = "TokenName";
    private const string TypeField = "Type";
    private const string DefaultObjectPrefix = "Default__";

    private sealed record Token(string Effect, string Name, JsonObject Placeholder);

    private static IReadOnlyList<Token> Tokens()
    {
        var names = CsvTables.Current([.. CsvTables.ReadTags(Export.Provider)])
            .Where(tag => tag.Table == EffectTable)
            .ToDictionary(tag => tag.NetId, tag => tag.Name);

        var paths = AssetRegistry.ReadAssets(Export.Provider)
            .GroupBy(asset => asset.AssetName.Text, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(named => named.Key, named => named.First().ObjectPath, StringComparer.OrdinalIgnoreCase);

        var read = new List<Token>();

        foreach (var document in Export.Loaded.Documents.Where(document => document.Type == EntityType.Effect))
        {
            if (document.Body["placeholders"]?.AsArray() is not { Count: > 0 } placeholders) continue;
            if (!names.TryGetValue(document.Id, out var effect) || !paths.TryGetValue(effect, out var objectPath)) continue;

            var cdo = Export.Provider.LoadPackage(AbilityPresentationIndex.PackagePath(objectPath)).GetExports()
                .First(export => export.Name.StartsWith(DefaultObjectPrefix, StringComparison.Ordinal));

            if (EffectUiData.Find(cdo) is not { } shown) continue;
            if (PropertyWalk.GetStruct(shown, DynamicDescriptionField) is not { } dynamic) continue;
            if (PropertyWalk.Get(dynamic, TokensField)?.GenericValue is not UScriptArray tokens) continue;

            foreach (var token in tokens.Properties
                         .Select(entry => entry?.GenericValue)
                         .OfType<FScriptStruct>()
                         .Select(entry => entry.StructType)
                         .OfType<IPropertyHolder>())
            {
                if (PropertyWalk.AsString(PropertyWalk.Get(token, TypeField)?.GenericValue) is not { } type ||
                    !type.EndsWith(CalculationClassType, StringComparison.Ordinal))
                {
                    continue;
                }

                if (PropertyWalk.GetString(token, TokenNameField) is not { } name) continue;

                var placeholder = placeholders.FirstOrDefault(entry =>
                    entry!["key"]!.GetValue<string>().Equals(name, StringComparison.OrdinalIgnoreCase));

                if (placeholder is not null) read.Add(new Token(effect, name, placeholder.AsObject()));
            }
        }

        return read;
    }

    [Fact]
    public void TheSpiritedVortexBuffHasATokenACalculationClassAnswers()
    {
        Assert.Contains(Tokens(), token => token.Effect == SpiritedVortexBuff);
    }

    [Fact]
    public void ATokenACalculationClassAnswersHasNoCoefficientOfATuningRow()
    {
        var tokens = Tokens();

        Assert.NotEmpty(tokens);
        Assert.All(tokens, token =>
        {
            Assert.Null(token.Placeholder["coefficient"]);
            Assert.Null(token.Placeholder["attribute"]);
        });
    }
}
