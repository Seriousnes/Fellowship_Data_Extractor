using CUE4Parse.FileProvider;
using CUE4Parse.UE4.Assets.Exports;
using CUE4Parse.UE4.Assets.Objects;

namespace FellowshipExtractor.Extraction;

public static class DescriptionTokens
{
    private const string TokenMagnitude = "Magnitude.ScalableFloatMagnitude";
    public const string Seconds = "seconds";
    private const string TypeField = "Type";
    private const string AbilityFloatType = "::AbilityDynamicTextFloat";
    private const string DataTableType = "::DataTable";
    private const string AttributeCalculationType = "::AttributeCalculation";
    private const string CalculationClassType = "::ModMagnitudeCalc";
    private const string TableRowField = "TableRow";
    private const string RowNameField = "RowName";

    public static Dictionary<string, Placeholder> Resolve(
        IPropertyHolder row,
        AbstractFileProvider provider,
        ConstantsTable constants,
        EffectCalculationPresets presets,
        string? tuning,
        string? ownAsset,
        ICollection<string> unbindableSpreadRows,
        HeroNames heroes,
        bool attributeModifierAlone = false)
    {
        var resolved = new Dictionary<string, Placeholder>(StringComparer.Ordinal);

        if (PropertyWalk.GetStruct(row, "DynamicDescription") is not { } dynamic) return resolved;
        if (PropertyWalk.Get(dynamic, "Tokens")?.GenericValue is not UScriptArray tokens) return resolved;

        foreach (var entry in tokens.Properties)
        {
            if (entry?.GenericValue is not FScriptStruct { StructType: IPropertyHolder token }) continue;
            if (PropertyWalk.GetString(token, "TokenName") is not { } name) continue;

            resolved[name] = ResolveOne(
                name,
                token,
                provider,
                constants,
                presets,
                tuning,
                ownAsset,
                unbindableSpreadRows,
                heroes,
                attributeModifierAlone);
        }

        return resolved;
    }

    public static Dictionary<string, Placeholder> Align(
        Dictionary<string, Placeholder> placeholders, string? description)
    {
        if (description is null) return placeholders;

        foreach (var written in Tokens(description))
        {
            if (placeholders.ContainsKey(written)) continue;

            var declared = placeholders.Keys.FirstOrDefault(
                k => k.Equals(written, StringComparison.OrdinalIgnoreCase));
            if (declared is null) continue;

            placeholders[written] = placeholders[declared];
            placeholders.Remove(declared);
        }

        return placeholders;
    }

    public static string? Renamed(
        Dictionary<string, Placeholder> placeholders, string? description, HeroNames heroes)
    {
        foreach (var written in placeholders.Keys.ToArray())
        {
            var shipped = heroes.Renamed(written);
            if (shipped.Equals(written, StringComparison.Ordinal)) continue;

            placeholders[shipped] = placeholders[written];
            placeholders.Remove(written);

            description = description?.Replace($"{{{written}}}", $"{{{shipped}}}", StringComparison.Ordinal);
        }

        return description;
    }

    /// <summary>The assets the tokens name, or none where a token names the asset they are on.</summary>
    public static IReadOnlySet<string>? Effects(IPropertyHolder row, string? ownAsset)
    {
        var named = Objects(row);

        return named.Count == 0 || ownAsset is not null && named.Contains(Named(ownAsset)) ? null : named;
    }

    /// <summary>Every asset the tokens name.</summary>
    public static IReadOnlySet<string> Objects(IPropertyHolder row)
    {
        var named = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (PropertyWalk.GetStruct(row, "DynamicDescription") is not { } dynamic) return named;
        if (PropertyWalk.Get(dynamic, "Tokens")?.GenericValue is not UScriptArray tokens) return named;

        foreach (var entry in tokens.Properties)
        {
            if (entry?.GenericValue is not FScriptStruct { StructType: IPropertyHolder token }) continue;
            if (PropertyWalk.GetString(token, "Object") is { Length: > 0 } objectPath) named.Add(Named(objectPath));
        }

        return named;
    }

    private static string Named(string objectPath)
    {
        var name = AbilityPresentationIndex.AssetName(objectPath);

        return name.EndsWith("_C", StringComparison.Ordinal) ? name[..^2] : name;
    }

    private static bool IsSelf(string objectPath, string? ownAsset)
    {
        if (ownAsset is null) return false;

        var named = AbilityPresentationIndex.AssetName(objectPath);
        if (named.EndsWith("_C", StringComparison.Ordinal)) named = named[..^2];

        var own = ownAsset.EndsWith("_C", StringComparison.Ordinal) ? ownAsset[..^2] : ownAsset;
        return named.Equals(own, StringComparison.OrdinalIgnoreCase);
    }

    public static IEnumerable<string> Tokens(string description)
    {
        var from = 0;
        while (description.IndexOf('{', from) is var open and >= 0)
        {
            var close = description.IndexOf('}', open + 1);
            if (close < 0) yield break;

            yield return description[(open + 1)..close];
            from = close + 1;
        }
    }

    private static Placeholder ResolveOne(
        string name,
        IPropertyHolder token,
        AbstractFileProvider provider,
        ConstantsTable constants,
        EffectCalculationPresets presets,
        string? tuning,
        string? ownAsset,
        ICollection<string> unbindableSpreadRows,
        HeroNames heroes,
        bool attributeModifierAlone)
    {
        var direct = ReadsAttribute(token) && PropertyWalk.GetStruct(token, "Attribute") is { } attribute
            ? PropertyWalk.GetString(attribute, "AttributeName")
            : null;

        var objectPath = PropertyWalk.GetString(token, "Object");
        var self = objectPath is not null && IsSelf(objectPath, ownAsset);

        var quantity = TokenCalculations.Of(Ordinal(token, "Calculation"));
        if (self && quantity == TokenQuantity.Unknown) quantity = TokenCalculations.ForName(name);

        var declared = new Placeholder
        {
            Quantity = quantity,
            Percent = Flag(token, "ShowPercent") ? true : null,
            Multiplies = Multiplied(token) ? true : null,
            ShowDamageType = Flag(token, "ShowDamageType") ? true : null,
            FromCalculationClass = OfType(token, CalculationClassType),
            Token = Declaration(token, direct, self ? null : objectPath),

            Unit = Flag(token, "ShowUnit") && quantity is TokenQuantity.Period or TokenQuantity.Duration
                ? Seconds
                : null,
        };

        if (declared.Token is { Type: TokenMagnitudes.PresetCalculation, Calculation: TokenMagnitudes.RemainingDuration })
        {
            declared = declared with { FromOwnConstants = true, Unit = Flag(token, "ShowUnit") ? Seconds : null };
        }

        var bare = declared with { ScalesOff = direct is null ? null : [direct] };

        if (TableRowOf(token) is not null) return bare with { FromTable = true };

        if (OwnConstant(token, constants) is { } own)
        {
            var made = Made(declared, direct, null, [own], tuning, heroes);

            if (objectPath is null || !ResolvedByAbility(token)) return made;

            return self
                ? made with { FromOwnConstants = true, DynamicTextFloatIdentifier = Identifier(token) }
                : made with { DynamicTextAbility = objectPath, DynamicTextFloatIdentifier = Identifier(token) };
        }

        if (objectPath is null) return bare;

        if (self)
        {
            return bare with
            {
                FromOwnConstants = true,
                DynamicTextFloatIdentifier = Identifier(token),
            };
        }

        var effect = GameplayEffects.Resolve(provider, constants, presets, objectPath, unbindableSpreadRows);
        declared = declared with
        {
            PresetSpread = effect.Spread,
            PresetSpreadOverridden = effect.SpreadOverridden,
            IgnoresHaste = effect.TickrateIgnoresHaste ? true : null,
        };

        var selected = Ordinal(token, "Type") == TokenCalculations.EffectType
            ? TokenCalculations.Select(effect.Constants ?? [], quantity)
            : effect.Constants ?? [];

        var captured = effect.CapturedAttributes;

        // The class's return is the token's number, so a row of the effect it reads is another quantity.
        if (declared.FromCalculationClass) selected = [];

        if (attributeModifierAlone && OfType(token, AttributeCalculationType) && direct is { Length: > 0 } read)
        {
            selected = OnAttribute(name, objectPath, effect, read, selected);
            captured = null;
        }

        if (selected.Any(binding => binding.Multiplies)) declared = declared with { Multiplies = true };

        var applied = Made(declared, direct, captured, selected, tuning, heroes);

        return ResolvedByAbility(token)
            ? applied with { DynamicTextAbility = objectPath, DynamicTextFloatIdentifier = Identifier(token) }
            : applied;
    }

    public static IEnumerable<string> TableRows(IPropertyHolder row)
    {
        if (PropertyWalk.GetStruct(row, "DynamicDescription") is not { } dynamic) yield break;
        if (PropertyWalk.Get(dynamic, "Tokens")?.GenericValue is not UScriptArray tokens) yield break;

        foreach (var entry in tokens.Properties)
        {
            if (entry?.GenericValue is FScriptStruct { StructType: IPropertyHolder token } &&
                TableRowOf(token) is { } tableRow)
            {
                yield return tableRow;
            }
        }
    }

    private static string? TableRowOf(IPropertyHolder token) =>
        PropertyWalk.AsString(PropertyWalk.Get(token, TypeField)?.GenericValue) is { } type &&
        type.EndsWith(DataTableType, StringComparison.Ordinal) &&
        PropertyWalk.GetStruct(token, TableRowField) is { } tableRow
            ? PropertyWalk.GetString(tableRow, RowNameField)
            : null;

    private static bool OfType(IPropertyHolder token, string named) =>
        PropertyWalk.AsString(PropertyWalk.Get(token, TypeField)?.GenericValue) is { } type &&
        type.EndsWith(named, StringComparison.Ordinal);

    private static IReadOnlyList<CurveBinding> OnAttribute(
        string name, string objectPath, EffectRef effect, string attribute, IReadOnlyList<CurveBinding> bindings)
    {
        var scopes = effect.Default is { } held ? GameplayEffects.ModifierScopesOn(held, attribute) : [];

        if (scopes is not [var scope])
        {
            throw new InvalidOperationException(
                $"The description token {name} reads {attribute} on {objectPath}, and the effect has {scopes.Count} " +
                "modifiers on that attribute. One modifier is read.");
        }

        return [.. bindings.Where(binding => binding.Property.StartsWith(scope, StringComparison.Ordinal))];
    }

    private static bool ResolvedByAbility(IPropertyHolder token) =>
        PropertyWalk.AsString(PropertyWalk.Get(token, TypeField)?.GenericValue) is { } type &&
        type.Contains(AbilityFloatType, StringComparison.Ordinal);

    /// <summary>
    /// An ability's function answers the token, so its <c>Attribute</c> is unread. The Wolf's Guile names
    /// <c>PhysicalDamageReduction</c> on one, and its ability answers with <c>IncomingDamageMultiplier</c> rows.
    /// </summary>
    private static bool ReadsAttribute(IPropertyHolder token) => !ResolvedByAbility(token);

    private static bool Flag(IPropertyHolder token, string name) =>
        PropertyWalk.Get(token, name)?.GenericValue is true;

    private static int? Ordinal(IPropertyHolder token, string name) =>
        PropertyWalk.AsOrdinal(PropertyWalk.Get(token, name)?.GenericValue);

    private static bool Multiplied(IPropertyHolder token) =>
        GameplayEffects.Multiplies(PropertyWalk.AsOrdinal(PropertyWalk.Get(token, "ModifierOp")?.GenericValue));

    private static int? Identifier(IPropertyHolder token) =>
        PropertyWalk.AsNumber(PropertyWalk.Get(token, "AbilityDynamicTextFloatIdentifier")?.GenericValue) is { } value
            ? (int)value
            : ResolvedByAbility(token) ? 0 : null;

    private static DynamicTextToken? Declaration(IPropertyHolder token, string? attribute, string? objectPath) =>
        PropertyWalk.GetString(token, TypeField) is { } type
            ? new DynamicTextToken(Member(type))
            {
                Calculation = PropertyWalk.GetString(token, "Calculation") is { } calculation ? Member(calculation) : null,
                Attribute = attribute,
                Object = objectPath,
                CalculationClass = PropertyWalk.GetString(token, "ModMagnitudeCalc"),
                SourceFunction = PropertyWalk.GetString(token, "CustomSourceFunction"),
                TableRow = TableRowOf(token),
                MagnitudeRow = OwnConstantRow(token),
                InvertValue = Flag(token, "InvertValue"),
                ShowModDescriptor = Flag(token, "ShowModDescriptor"),
                ShowAllLevels = Flag(token, TraitDescriptions.AllLevelsField),
            }
            : null;

    private static string? OwnConstantRow(IPropertyHolder token) =>
        PropertyWalk.GetStruct(token, "Magnitude") is { } magnitude &&
        PropertyWalk.GetStruct(magnitude, "ScalableFloatMagnitude") is { } scalable &&
        PropertyWalk.GetStruct(scalable, "Curve") is { } curve
            ? PropertyWalk.GetString(curve, RowNameField)
            : null;

    private static string Member(string qualified) => qualified[(qualified.LastIndexOf(':') + 1)..];

    private static CurveBinding? OwnConstant(IPropertyHolder token, ConstantsTable constants) =>
        CurveBindings.Collect(token, constants)
            .FirstOrDefault(b => b.Property.Equals(TokenMagnitude, StringComparison.Ordinal));

    private static Placeholder Made(
        Placeholder declared,
        string? direct,
        IReadOnlyList<string>? captured,
        IReadOnlyList<CurveBinding> bindings,
        string? tuning,
        HeroNames heroes)
    {
        var scaling = new SortedSet<string>(StringComparer.Ordinal);
        if (direct is not null) scaling.Add(direct);
        foreach (var attribute in captured ?? []) scaling.Add(attribute);

        var numbers = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var binding in bindings) Numbers.Add(numbers, binding, tuning, heroes);

        if (scaling.Count == 0 && numbers.Count == 0) return declared;

        return declared with
        {
            ScalesOff = scaling.Count == 0 ? null : [.. scaling],
            Constants = numbers.Count == 0 ? null : numbers,
        };
    }
}
