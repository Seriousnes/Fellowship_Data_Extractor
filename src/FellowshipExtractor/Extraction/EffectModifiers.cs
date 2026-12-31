using CUE4Parse.FileProvider;
using CUE4Parse.MappingsProvider;
using CUE4Parse.UE4.Assets.Exports;
using CUE4Parse.UE4.Assets.Objects;

using Fellowship.SDK.Models;

namespace FellowshipExtractor.Extraction;

public sealed record EffectMagnitudes(
    IReadOnlyList<EffectModifier> Modifiers,
    IReadOnlyDictionary<string, IReadOnlyDictionary<string, double>> Talents)
{
    public static readonly EffectMagnitudes None =
        new([], new Dictionary<string, IReadOnlyDictionary<string, double>>(StringComparer.Ordinal));

    public IReadOnlyList<string> DurationGates { get; init; } = [];

    /// <summary>
    /// The duration a custom duration calculation answers when its source holds one tag it tests, for each tag whose
    /// answer differs from the bare one.
    /// </summary>
    public IReadOnlyDictionary<string, double> DurationsByTag { get; init; } =
        new Dictionary<string, double>(StringComparer.Ordinal);
}

public sealed record SlotUse(string Attribute, string? Op, string? Row, string? SetByCallerTag, bool Executed)
{
    public IReadOnlyList<string> Required { get; init; } = [];
}

public static class EffectModifiers
{
    private const string ModifiersField = "Modifiers";
    private const string AttributeField = "Attribute";
    private const string AttributeNameField = "AttributeName";
    private const string ModifierOpField = "ModifierOp";
    private const string MagnitudeField = "ModifierMagnitude";
    private const string DurationField = "DurationMagnitude";
    private const string CalculationTypeField = "MagnitudeCalculationType";
    private const string ScalableField = "ScalableFloatMagnitude";
    private const string AttributeBasedField = "AttributeBasedMagnitude";
    private const string CoefficientField = "Coefficient";
    private const string BackingField = "BackingAttribute";
    private const string CapturedField = "AttributeToCapture";
    private const string ComponentSuffix = "EffectComponent";
    private const string ExecutionsField = "Executions";
    private const string CalculationModifiersField = "CalculationModifiers";
    private const string CapturedAttributeField = "CapturedAttribute";
    internal const string RequireTagsField = "RequireTags";
    private const string SetByCallerKind = "SetByCaller";
    private const string SetByCallerField = "SetByCallerMagnitude";
    private const string DataTagField = "DataTag";
    private const string TagNameField = "TagName";

    internal const string IgnoreTagsField = "IgnoreTags";
    internal const string SourceTagsField = "SourceTags";
    internal const string TargetTagsField = "TargetTags";
    public const string TargetMark = "~target:";

    private static readonly string[] TagFilterFields = [SourceTagsField, TargetTagsField];

    private const string OpEnum = GameplayEffects.OpEnum;
    private const string KindEnum = "EGameplayEffectMagnitudeCalculation";

    private const string ScalableFloat = "ScalableFloat";
    private const string AttributeBased = "AttributeBased";
    private const string CustomCalculationClass = "CustomCalculationClass";

    private const string TalentSegment = "Talent";
    private const string TalentsSegment = "Talents";
    private const int MaxGates = 16;

    private readonly record struct Slot(
        string Attribute, string? Op, IPropertyHolder Magnitude, bool Declared, IPropertyHolder? Modifier = null);

    public static EffectMagnitudes Of(
        UObject? cdo, AbstractFileProvider provider, ConstantsTable constants, TypeMappings mappings,
        Func<string, double?>? capturedBy)
    {
        if (cdo is null) return EffectMagnitudes.None;

        var slots = Slots(cdo, mappings);
        if (slots.Count == 0) return EffectMagnitudes.None;

        var effect = EffectContext.For(cdo, capturedBy);
        var modifiers = new List<EffectModifier>();
        var talents = new Dictionary<string, Dictionary<string, double>>(StringComparer.Ordinal);
        var durationGates = new SortedSet<string>(StringComparer.Ordinal);
        var durationsByTag = new SortedDictionary<string, double>(StringComparer.Ordinal);

        foreach (var slot in slots)
        {
            var declared = PropertyWalk.GetString(slot.Magnitude, CalculationTypeField);
            var kind = EnumOrdinals.Member(mappings, KindEnum, declared) ?? ScalableFloat;
            var custom = kind.Equals(CustomCalculationClass, StringComparison.Ordinal);

            var gates = custom ? new List<string>() : null;
            var read = Read(slot.Magnitude, kind, provider, constants, gates, effect);
            var scaling = kind.Equals(AttributeBased, StringComparison.Ordinal)
                ? Captured(slot.Magnitude, constants)
                : null;

            var computed = custom && !read.HasValue ? MagnitudeCalculations.Formula(slot.Magnitude, provider, constants) : null;

            if (Emits(slot, read, scaling))
            {
                modifiers.Add(new EffectModifier(slot.Attribute)
                {
                    Op = slot.Op,
                    Value = read.Value,
                    ValueLow = read.Low,
                    ValueHigh = read.High,
                Ranks = read.Ranks,
                    Coefficient = scaling?.Coefficient ?? computed?.Coefficient,
                    ScalesOff = scaling?.Attribute is { } captured ? [captured] : computed?.Attributes,
                    Formula = computed?.Text,
                    SetByCaller = SetByCallerTag(slot.Magnitude, kind),
                    Row = Row(slot.Magnitude, kind),
                    SourceRequireTags = FilterTags(slot.Modifier, SourceTagsField, RequireTagsField),
                    SourceIgnoreTags = FilterTags(slot.Modifier, SourceTagsField, IgnoreTagsField),
                    TargetRequireTags = FilterTags(slot.Modifier, TargetTagsField, RequireTagsField),
                    TargetIgnoreTags = FilterTags(slot.Modifier, TargetTagsField, IgnoreTagsField),
                });
            }

            if (gates is { Count: > 0 }) Vary(slot, read, gates, provider, constants, talents, durationsByTag, effect);
            if (gates is { Count: > 0 } && slot.Attribute.Equals(DurationField, StringComparison.Ordinal)) durationGates.UnionWith(gates);
        }

        return new EffectMagnitudes(
            modifiers,
            talents.ToDictionary(
                talent => talent.Key,
                talent => (IReadOnlyDictionary<string, double>)talent.Value,
                StringComparer.Ordinal))
        {
            DurationGates = [.. durationGates],
            DurationsByTag = new Dictionary<string, double>(durationsByTag, StringComparer.Ordinal),
        };
    }

    public static IReadOnlyDictionary<string, IReadOnlyList<EffectModifier>> Gated(
        UObject? effect, AbstractFileProvider provider, ConstantsTable constants, TypeMappings mappings)
    {
        var gated = new Dictionary<string, List<EffectModifier>>(StringComparer.Ordinal);
        if (effect is null) return new Dictionary<string, IReadOnlyList<EffectModifier>>(StringComparer.Ordinal);

        foreach (var (attribute, modifier, _) in GatedSlots(effect))
        {
            var required = Required(modifier);

            if (required.Length == 0) continue;
            if (PropertyWalk.GetStruct(modifier, MagnitudeField) is not { } magnitude) continue;

            var declared = PropertyWalk.GetString(magnitude, CalculationTypeField);
            var kind = EnumOrdinals.Member(mappings, KindEnum, declared) ?? ScalableFloat;
            var read = Read(magnitude, kind, provider, constants, null, EffectContext.For(effect, null));
            var scaling = kind.Equals(AttributeBased, StringComparison.Ordinal)
                ? Captured(magnitude, constants)
                : null;

            if (!read.HasValue && scaling?.Attribute is null) continue;

            var stated = new EffectModifier(attribute)
            {
                Op = EnumOrdinals.Member(mappings, OpEnum, PropertyWalk.GetString(modifier, ModifierOpField)),
                Value = read.Value,
                ValueLow = read.Low,
                ValueHigh = read.High,
                Ranks = read.Ranks,
                Coefficient = scaling?.Coefficient,
                ScalesOff = scaling?.Attribute is { } captured ? [captured] : null,
                Row = Row(magnitude, kind),
            };

            foreach (var tag in required)
            {
                if (!gated.TryGetValue(tag, out var under)) gated[tag] = under = [];
                if (!under.Contains(stated)) under.Add(stated);
            }
        }

        return gated.ToDictionary(
            entry => entry.Key,
            entry => (IReadOnlyList<EffectModifier>)entry.Value,
            StringComparer.Ordinal);
    }

    /// <summary>The attribute and coefficients of a duration magnitude of the attribute-based kind.</summary>
    public static DurationScaling? DurationScalingOf(UObject? cdo, ConstantsTable constants, TypeMappings mappings)
    {
        if (cdo is null || PropertyWalk.GetStruct(cdo, DurationField) is not { } duration) return null;

        var kind = EnumOrdinals.Member(mappings, KindEnum, PropertyWalk.GetString(duration, CalculationTypeField));

        if (!AttributeBased.Equals(kind, StringComparison.Ordinal)) return null;
        if (Captured(duration, constants) is not { Attribute: { } attribute, Coefficient: { } coefficient }) return null;

        var ranks = PropertyWalk.GetStruct(duration, AttributeBasedField) is { } based &&
                    PropertyWalk.GetStruct(based, CoefficientField) is { } scalable
            ? MagnitudeCalculations.ScalableRanks(scalable, constants)
            : null;

        return new DurationScaling(attribute, ranks ?? [coefficient]);
    }

    public static IEnumerable<SlotUse> Uses(UObject? effect, TypeMappings mappings)
    {
        if (effect is null) yield break;

        foreach (var (attribute, modifier, executed) in GatedSlots(effect))
        {
            if (PropertyWalk.GetStruct(modifier, MagnitudeField) is not { } magnitude) continue;

            var kind = EnumOrdinals.Member(mappings, KindEnum, PropertyWalk.GetString(magnitude, CalculationTypeField))
                ?? ScalableFloat;
            var op = EnumOrdinals.Member(mappings, OpEnum, PropertyWalk.GetString(modifier, ModifierOpField));

            yield return new SlotUse(attribute, op, Row(magnitude, kind), SetByCallerTag(magnitude, kind), executed)
            {
                Required = Required(modifier),
            };
        }
    }

    private static string? SetByCallerTag(IPropertyHolder magnitude, string kind) =>
        kind.Equals(SetByCallerKind, StringComparison.Ordinal) &&
        PropertyWalk.GetStruct(magnitude, SetByCallerField) is { } supplied &&
        PropertyWalk.GetStruct(supplied, DataTagField) is { } named &&
        PropertyWalk.GetString(named, TagNameField) is { Length: > 0 } tag
            ? tag
            : null;

    private static string[] Required(IPropertyHolder modifier) =>
        [
            .. TagFilterFields
                .SelectMany(filter => (FilterTags(modifier, filter, RequireTagsField) ?? [])
                    .Select(tag => filter == TargetTagsField ? TargetMark + tag : tag))
                .Distinct(StringComparer.Ordinal),
        ];

    /// <summary>One tag list of a modifier's <c>SourceTags</c> or <c>TargetTags</c> requirements; null when it is empty.</summary>
    internal static string[]? FilterTags(IPropertyHolder? modifier, string filter, string field) =>
        modifier is not null &&
        PropertyWalk.GetStruct(modifier, filter) is { } requirements &&
        PropertyWalk.GetTags(requirements, field) is { Length: > 0 } tags
            ? tags
            : null;

    private static IEnumerable<(string Attribute, IPropertyHolder Modifier, bool Executed)> GatedSlots(UObject effect)
    {
        foreach (var modifier in Structs(effect, ModifiersField))
        {
            if (PropertyWalk.GetStruct(modifier, AttributeField) is not { } attribute) continue;
            if (PropertyWalk.GetString(attribute, AttributeNameField) is not { } named) continue;

            yield return (named, modifier, false);
        }

        foreach (var execution in Structs(effect, ExecutionsField))
        {
            foreach (var modifier in Structs(execution, CalculationModifiersField))
            {
                if (PropertyWalk.GetStruct(modifier, CapturedAttributeField) is not { } captured) continue;
                if (PropertyWalk.GetStruct(captured, CapturedField) is not { } attribute) continue;
                if (PropertyWalk.GetString(attribute, AttributeNameField) is not { } named) continue;

                yield return (named, modifier, true);
            }
        }
    }

    private static string? Row(IPropertyHolder magnitude, string kind)
    {
        var scalable = kind.Equals(AttributeBased, StringComparison.Ordinal)
            ? PropertyWalk.GetStruct(magnitude, AttributeBasedField) is { } based
                ? PropertyWalk.GetStruct(based, CoefficientField)
                : null
            : PropertyWalk.GetStruct(magnitude, ScalableField);

        var row = scalable is not null && PropertyWalk.GetStruct(scalable, "Curve") is { } curve
            ? PropertyWalk.GetString(curve, "RowName")
            : null;

        return row is null || row.Length == 0 || row.Equals("None", StringComparison.Ordinal) ? null : row;
    }

    private static IEnumerable<IPropertyHolder> Structs(IPropertyHolder holder, string field)
    {
        if (PropertyWalk.Get(holder, field)?.GenericValue is not UScriptArray entries) yield break;

        foreach (var entry in entries.Properties)
        {
            if (entry?.GenericValue is FScriptStruct { StructType: IPropertyHolder held }) yield return held;
        }
    }

    private static bool Emits(Slot slot, MagnitudeReading read, (double? Coefficient, string? Attribute)? scaling)
    {
        if (slot.Declared) return true;

        return slot.Attribute.Equals(DurationField, StringComparison.Ordinal)
            ? read.Low is not null
            : read.HasValue || scaling?.Attribute is not null;
    }

    private static List<Slot> Slots(UObject cdo, TypeMappings mappings)
    {
        var slots = new List<Slot>();

        if (PropertyWalk.Get(cdo, ModifiersField)?.GenericValue is UScriptArray declared)
        {
            foreach (var entry in declared.Properties)
            {
                if (entry?.GenericValue is not FScriptStruct { StructType: IPropertyHolder modifier }) continue;
                if (PropertyWalk.GetStruct(modifier, AttributeField) is not { } attribute) continue;
                if (PropertyWalk.GetString(attribute, AttributeNameField) is not { } named) continue;
                if (PropertyWalk.GetStruct(modifier, MagnitudeField) is not { } magnitude) continue;

                slots.Add(new Slot(
                    named,
                    EnumOrdinals.Member(mappings, OpEnum, PropertyWalk.GetString(modifier, ModifierOpField)),
                    magnitude,
                    true,
                    modifier));
            }
        }

        foreach (var export in cdo.Owner?.GetExports() ?? [])
        {
            if (!export.ExportType.EndsWith(ComponentSuffix, StringComparison.Ordinal)) continue;

            foreach (var property in export.Properties)
            {
                if (property.Tag?.GenericValue is not FScriptStruct { StructType: IPropertyHolder held }) continue;
                if (!IsMagnitude(held)) continue;

                slots.Add(new Slot(property.Name.Text, null, held, false));
            }
        }

        if (PropertyWalk.GetStruct(cdo, DurationField) is { } duration)
        {
            slots.Add(new Slot(DurationField, null, duration, false));
        }

        return slots;
    }

    private static bool IsMagnitude(IPropertyHolder held) =>
        held.Properties.Any(property =>
            property.Name.Text.Equals(CalculationTypeField, StringComparison.Ordinal) ||
            property.Name.Text.Equals(ScalableField, StringComparison.Ordinal));

    private static MagnitudeReading Read(
        IPropertyHolder magnitude,
        string kind,
        AbstractFileProvider provider,
        ConstantsTable constants,
        ICollection<string>? gates,
        EffectContext? effect)
    {
        if (kind.Equals(ScalableFloat, StringComparison.Ordinal))
        {
            return PropertyWalk.GetStruct(magnitude, ScalableField) is { } scalable &&
                   MagnitudeCalculations.Scalable(scalable, constants) is { } value
                ? new MagnitudeReading(Math.Round(value, 10), null, null)
                {
                    Ranks = MagnitudeCalculations.ScalableRanks(scalable, constants),
                }
                : MagnitudeReading.None;
        }

        return kind.Equals(CustomCalculationClass, StringComparison.Ordinal)
            ? MagnitudeCalculations.Reduced(magnitude, provider, constants, null, gates, effect)
            : MagnitudeReading.None;
    }

    private static (double? Coefficient, string? Attribute)? Captured(
        IPropertyHolder magnitude, ConstantsTable constants)
    {
        if (PropertyWalk.GetStruct(magnitude, AttributeBasedField) is not { } based) return null;

        var coefficient = PropertyWalk.GetStruct(based, CoefficientField) is { } scalable
            ? MagnitudeCalculations.Scalable(scalable, constants)
            : null;

        var captured = PropertyWalk.GetStruct(based, BackingField) is { } backing &&
                       PropertyWalk.GetStruct(backing, CapturedField) is { } attribute
            ? PropertyWalk.GetString(attribute, AttributeNameField)
            : null;

        return (coefficient is { } scaled ? Math.Round(scaled, 10) : null, captured);
    }

    private static void Vary(
        Slot slot,
        MagnitudeReading bare,
        IReadOnlyList<string> bareGates,
        AbstractFileProvider provider,
        ConstantsTable constants,
        Dictionary<string, Dictionary<string, double>> talents,
        IDictionary<string, double> durationsByTag,
        EffectContext? effect)
    {
        var seen = new HashSet<string>(bareGates, StringComparer.Ordinal);
        var pending = new Queue<string>(seen);

        while (pending.Count > 0 && seen.Count <= MaxGates)
        {
            var gate = pending.Dequeue();
            var found = new List<string>();

            var read = MagnitudeCalculations.Reduced(
                slot.Magnitude, provider, constants, new HashSet<string>([gate], StringComparer.Ordinal), found, effect);

            foreach (var next in found)
            {
                if (seen.Add(next)) pending.Enqueue(next);
            }

            if (read.Value is not { } value || value == bare.Value) continue;
            if (slot.Attribute.Equals(DurationField, StringComparison.Ordinal)) durationsByTag[gate] = value;
            if (Talent(gate) is not { } named) continue;

            if (!talents.TryGetValue(named, out var fields)) talents[named] = fields = new(StringComparer.Ordinal);

            fields[Field(slot.Attribute)] = value;
        }
    }

    private static string Field(string attribute) =>
        attribute.Equals(DurationField, StringComparison.Ordinal) ? Numbers.Duration : attribute;

    private static string? Talent(string tag)
    {
        var segments = tag.Split('.');

        var at = Array.FindIndex(
            segments,
            segment => segment.Equals(TalentSegment, StringComparison.Ordinal) ||
                       segment.Equals(TalentsSegment, StringComparison.Ordinal));

        return at < 0 || at + 1 >= segments.Length ? null : segments[^1];
    }
}
