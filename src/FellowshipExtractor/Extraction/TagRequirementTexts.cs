using CUE4Parse.FileProvider;
using CUE4Parse.UE4.AssetRegistry.Objects;
using CUE4Parse.UE4.Assets.Exports;
using CUE4Parse.UE4.Assets.Exports.Engine;
using CUE4Parse.UE4.Assets.Objects;

namespace FellowshipExtractor.Extraction;

public sealed class TagRequirementTexts
{
    public const string RowStructure = "/Script/fellowship.CRDynamicTextTableTagReqsRow";

    private const string RequirementsField = "Requirements";
    private const string DynamicTextField = "DynamicText";
    private const string TextField = "Text";
    private const string TokensField = "Tokens";
    private const string TokenNameField = "TokenName";
    private const string ObjectField = "Object";
    private const string IdentifierField = "AbilityDynamicTextFloatIdentifier";
    private const string PercentField = "ShowPercent";

    private readonly Dictionary<string, string> _byRow = new(StringComparer.OrdinalIgnoreCase);

    public TagRequirementTexts(AbstractFileProvider provider, IReadOnlyList<FAssetData> assets, ConstantsTable constants)
    {
        foreach (var objectPath in TableFinder.ByRowStructure(assets, RowStructure))
        {
            if (!provider.TryLoadPackageObject<UDataTable>(
                AbilityPresentationIndex.PackagePath(objectPath), out var table)) continue;

            foreach (var (key, row) in table.RowMap)
            {
                var texts = Structs(row, RequirementsField)
                    .Select(requirement => PropertyWalk.GetStruct(requirement, DynamicTextField))
                    .OfType<IPropertyHolder>()
                    .Select(text => Filled(text, provider, constants))
                    .OfType<string>()
                    .ToArray();

                if (texts is [var only]) _byRow[key.Text] = only;
            }
        }
    }

    public string? ForRow(string row) => _byRow.GetValueOrDefault(row);

    private static string? Filled(IPropertyHolder holder, AbstractFileProvider provider, ConstantsTable constants)
    {
        if (PropertyWalk.GetText(holder, TextField) is not { Length: > 0 } text) return null;

        foreach (var token in Structs(holder, TokensField))
        {
            if (PropertyWalk.GetString(token, TokenNameField) is not { } name) continue;
            if (PropertyWalk.GetString(token, ObjectField) is not { } path) continue;
            if (ClassDefaults.Load(path, provider) is not { } ability) continue;

            var identifier = PropertyWalk.AsOrdinal(PropertyWalk.Get(token, IdentifierField)?.GenericValue) ?? 0;
            if (MappedTextFloats.Read(ability, identifier, constants) is not { } values) continue;

            var percent = PropertyWalk.Get(token, PercentField)?.GenericValue is true;

            text = text.Replace(
                $"{{{name}}}",
                string.Join(
                    TraitDescriptions.RankSeparator,
                    values.Select(value => percent
                        ? DynamicTextRows.Printed(value * 100) + "%"
                        : DynamicTextRows.Printed(value))),
                StringComparison.Ordinal);
        }

        return text;
    }

    private static IEnumerable<IPropertyHolder> Structs(IPropertyHolder holder, string field)
    {
        if (PropertyWalk.Get(holder, field)?.GenericValue is not UScriptArray entries) yield break;

        foreach (var entry in entries.Properties)
        {
            if (entry?.GenericValue is FScriptStruct { StructType: IPropertyHolder held }) yield return held;
        }
    }
}
