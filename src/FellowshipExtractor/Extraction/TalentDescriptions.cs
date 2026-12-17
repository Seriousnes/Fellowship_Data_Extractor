using CUE4Parse.FileProvider;
using CUE4Parse.MappingsProvider;
using CUE4Parse.UE4.Assets.Exports;
using CUE4Parse.UE4.Assets.Objects;

namespace FellowshipExtractor.Extraction;

public sealed record TalentDescription(string Text, IReadOnlyDictionary<string, Placeholder> Placeholders);

public sealed class TalentDescriptions(
    AbstractFileProvider provider,
    ConstantsTable constants,
    EffectCalculationPresets presets,
    TypeMappings mappings,
    ICollection<string> unbindableSpreadRows,
    Func<string, UObject, string?> printed)
{
    public const string Field = "DynamicDetailedDescription";

    private const string TextField = "Text";
    private const string TokensField = "Tokens";
    private const string TokenNameField = "TokenName";
    private const string TypeField = "Type";
    private const string ObjectField = "Object";
    private const string CalculationField = "Calculation";
    private const string AttributeField = "Attribute";
    private const string AttributeNameField = "AttributeName";
    private const string PercentField = "ShowPercent";
    private const string UnitField = "ShowUnit";
    private const string InvertField = "InvertValue";
    private const string EnumScope = "::";
    private const string AttributeCalculationType = "AttributeCalculation";
    private const string PresetCalculationType = "PresetCalculation";
    private const string MagnitudeType = "Magnitude";
    private const string MagnitudeProperty = "Magnitude.ScalableFloatMagnitude";
    private const string DisplayNameCalculation = "DisplayName";
    private const string ClassSuffix = "_C";
    private const string NoRow = "None";

    public TalentDescription? Of(string talent, IPropertyHolder row)
    {
        if (PropertyWalk.GetStruct(row, Field) is not { } dynamic) return null;
        if (PropertyWalk.GetText(dynamic, TextField) is not { } text) return null;

        var placeholders = new Dictionary<string, Placeholder>(StringComparer.Ordinal);

        if (PropertyWalk.Get(dynamic, TokensField)?.GenericValue is UScriptArray tokens)
        {
            foreach (var entry in tokens.Properties)
            {
                if (entry?.GenericValue is not FScriptStruct { StructType: IPropertyHolder token }) continue;
                if (PropertyWalk.GetString(token, TokenNameField) is not { } name) continue;

                placeholders[name] = Resolve(talent, name, token);
            }
        }

        return new TalentDescription(text, DescriptionTokens.Align(placeholders, text));
    }

    private Placeholder Resolve(string talent, string name, IPropertyHolder token)
    {
        var type = PropertyWalk.GetString(token, TypeField);

        if (Member(type, MagnitudeType)) return Scaled(talent, name, token);

        var attributed = Member(type, AttributeCalculationType);
        var preset = Member(type, PresetCalculationType);

        if (!attributed && !preset)
        {
            throw new InvalidOperationException(
                $"{talent}'s description token {name} is of type {type}, and a talent description token is read as an " +
                $"{AttributeCalculationType}, a {PresetCalculationType} or a {MagnitudeType} alone.");
        }

        var objectPath = PropertyWalk.GetString(token, ObjectField);

        if (preset && Member(PropertyWalk.GetString(token, CalculationField), DisplayNameCalculation))
        {
            return Named(talent, name, objectPath);
        }

        var effect = objectPath is null
            ? new EffectRef()
            : GameplayEffects.Resolve(provider, constants, presets, objectPath, unbindableSpreadRows);

        if (effect.Default is null)
        {
            throw new InvalidOperationException(
                $"{talent}'s description token {name} names the effect {objectPath}, and no default object loads.");
        }

        return attributed ? Attributed(talent, name, token, effect) : Preset(talent, name, token, effect);
    }

    private Placeholder Scaled(string talent, string name, IPropertyHolder token)
    {
        var binding = CurveBindings.Collect(token, constants)
            .FirstOrDefault(bound => bound.Property.Equals(MagnitudeProperty, StringComparison.Ordinal));

        if (binding is not { Value: { } value })
        {
            throw new InvalidOperationException(
                $"{talent}'s description token {name} reads its {MagnitudeType} from the row {binding?.RowName ?? NoRow}, " +
                "and the row has no value.");
        }

        return new Placeholder
        {
            Value = value,
            Percent = Flag(token, PercentField) ? true : null,
            Unit = Flag(token, UnitField) ? DescriptionTokens.Seconds : null,
            Constants = Bound(binding.RowName, value),
        };
    }

    private Placeholder Named(string talent, string name, string? objectPath)
    {
        if (objectPath is null ||
            ClassDefaults.Load(objectPath, provider) is not { } asset ||
            printed(ClassName(objectPath), asset) is not { } text)
        {
            throw new InvalidOperationException(
                $"{talent}'s description token {name} prints the {DisplayNameCalculation} of {objectPath}, and the " +
                "asset has no name.");
        }

        return new Placeholder { Text = text };
    }

    private Placeholder Attributed(string talent, string name, IPropertyHolder token, EffectRef effect)
    {
        var attribute = PropertyWalk.GetStruct(token, AttributeField) is { } held
            ? PropertyWalk.GetString(held, AttributeNameField)
            : null;

        var modifiers = EffectModifiers.Of(effect.Default, provider, constants, mappings, null).Modifiers
            .Where(modifier => modifier.Attribute == attribute)
            .ToArray();

        if (attribute is null || modifiers is not [{ Value: { } value } modifier])
        {
            throw new InvalidOperationException(
                $"{talent}'s description token {name} reads {attribute} on {effect.Default!.Name}, and the effect has " +
                $"{modifiers.Length} modifiers on that attribute. One modifier with a value is read.");
        }

        var multiplies = modifier.Op is { } op && GameplayEffects.MultiplyingOps.Contains(op, StringComparer.Ordinal);
        var inverted = Flag(token, InvertField);

        if (inverted && !multiplies)
        {
            throw new InvalidOperationException(
                $"{talent}'s description token {name} sets {InvertField} on the {modifier.Op} modifier of {attribute}, " +
                $"and {Reductions.Format} is the print of a multiplying modifier alone.");
        }

        return new Placeholder
        {
            Value = value,
            Percent = Flag(token, PercentField) ? true : null,
            Multiplies = multiplies ? true : null,
            Format = inverted ? Reductions.Format : null,
            Constants = Bound(modifier.Row, value),
        };
    }

    private static Placeholder Preset(string talent, string name, IPropertyHolder token, EffectRef effect)
    {
        var quantity = TokenCalculations.Of(
            PropertyWalk.AsOrdinal(PropertyWalk.Get(token, CalculationField)?.GenericValue));

        var bound = quantity is TokenQuantity.Duration or TokenQuantity.Period
            ? TokenCalculations.Holding(effect.Constants ?? [], quantity)
            : [];

        if (bound is not [{ Value: { } value } binding])
        {
            throw new InvalidOperationException(
                $"{talent}'s description token {name} reads the {quantity} of {effect.Default!.Name}, and the effect " +
                $"binds {bound.Count} rows for it. One row with a value is read.");
        }

        return new Placeholder
        {
            Quantity = quantity,
            Value = value,
            Unit = Flag(token, UnitField) ? DescriptionTokens.Seconds : null,
            Tickrate = quantity == TokenQuantity.Period ? true : null,
            IgnoresHaste = effect.TickrateIgnoresHaste ? true : null,
            Constants = Bound(binding.RowName, value),
        };
    }

    private static Dictionary<string, object?>? Bound(string? row, double value) =>
        row is null or NoRow ? null : new Dictionary<string, object?>(StringComparer.Ordinal) { [row] = value };

    private static bool Flag(IPropertyHolder token, string name) =>
        PropertyWalk.Get(token, name)?.GenericValue is true;

    private static bool Member(string? qualified, string member) =>
        qualified?.EndsWith(EnumScope + member, StringComparison.Ordinal) is true;

    private static string ClassName(string objectPath)
    {
        var name = AbilityPresentationIndex.AssetName(objectPath);

        return name.EndsWith(ClassSuffix, StringComparison.Ordinal) ? name[..^ClassSuffix.Length] : name;
    }
}
