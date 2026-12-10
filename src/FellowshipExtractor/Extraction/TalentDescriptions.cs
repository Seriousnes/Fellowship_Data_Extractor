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
    ICollection<string> unbindableSpreadRows)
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
        var attributed = type?.EndsWith(EnumScope + AttributeCalculationType, StringComparison.Ordinal) is true;
        var preset = type?.EndsWith(EnumScope + PresetCalculationType, StringComparison.Ordinal) is true;

        if (!attributed && !preset)
        {
            throw new InvalidOperationException(
                $"{talent}'s description token {name} is of type {type}, and a talent description token is read as an " +
                $"{AttributeCalculationType} or a {PresetCalculationType} alone.");
        }

        var objectPath = PropertyWalk.GetString(token, ObjectField);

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
}
