using CUE4Parse.FileProvider;
using CUE4Parse.UE4.Assets.Exports;
using CUE4Parse.UE4.Assets.Objects;

using Fellowship.SDK.Models;

namespace FellowshipExtractor.Extraction;

/// <summary>
/// The attribute-based modifiers an effect's executions apply. Each execution in <c>Executions</c>, inherited from the
/// nearest class declaring it, names its calculation class and lists its <c>CalculationModifiers</c>. A modifier whose
/// magnitude is <c>AttributeBased</c> and evaluates the backing attribute's magnitude is read, onto a captured
/// attribute or a transient aggregator. Seething Poison's Creeping Death modifier is one. <see cref="SetByCallers"/>
/// and <see cref="Stated"/> read the modifiers of the other magnitude types.
/// </summary>
public static class CalculationModifiers
{
    private const string ExecutionsField = "Executions";
    private const string ClassField = "CalculationClass";
    private const string ModifiersField = "CalculationModifiers";
    private const string CapturedField = "CapturedAttribute";
    private const string CaptureField = "AttributeToCapture";
    private const string AttributeNameField = "AttributeName";
    private const string SourceField = "AttributeSource";
    private const string SnapshotField = "bSnapshot";
    private const string AggregatorTypeField = "AggregatorType";
    private const string TransientAggregator = "Transient";
    private const string TransientIdentifierField = "TransientAggregatorIdentifier";
    private const string TagNameField = "TagName";
    private const string OpField = "ModifierOp";
    private const string MagnitudeField = "ModifierMagnitude";
    private const string CalculationTypeField = "MagnitudeCalculationType";
    private const string AttributeBased = "AttributeBased";
    private const string AttributeBasedField = "AttributeBasedMagnitude";
    private const string AttributeCalculationTypeField = "AttributeCalculationType";
    private const string AttributeMagnitude = "AttributeMagnitude";
    private const string CoefficientField = "Coefficient";
    private const string PreMultiplyField = "PreMultiplyAdditiveValue";
    private const string PostMultiplyField = "PostMultiplyAdditiveValue";
    private const string BackingField = "BackingAttribute";
    private const string ValueField = "Value";
    private const string CurveField = "Curve";
    private const string CurveTableField = "CurveTable";
    private const string RowField = "RowName";
    private const string NoName = "None";
    private const string SetByCallerType = "SetByCaller";
    private const string SetByCallerField = "SetByCallerMagnitude";
    private const string DataTagField = "DataTag";
    private const string ScalableFloatType = "ScalableFloat";
    private const string ScalableFloatField = "ScalableFloatMagnitude";
    private const string CustomType = "CustomCalculationClass";
    private const string CustomField = "CustomMagnitude";
    private const string CustomClassField = "CalculationClassMagnitude";

    public static IReadOnlyList<CalculationModifier> Of(UObject effect, AbstractFileProvider provider, ConstantsTable constants)
    {
        if (ClassDefaults.Inherited(effect, ExecutionsField, provider)?.GenericValue is not UScriptArray executions) return [];

        var found = new List<CalculationModifier>();

        foreach (var element in executions.Properties)
        {
            if (element?.GenericValue is not FScriptStruct { StructType: IPropertyHolder execution }) continue;
            if (Leaf(PropertyWalk.GetString(execution, ClassField)) is not { } calculation) continue;
            if (PropertyWalk.Get(execution, ModifiersField)?.GenericValue is not UScriptArray modifiers) continue;

            foreach (var entry in modifiers.Properties)
            {
                if (entry?.GenericValue is not FScriptStruct { StructType: IPropertyHolder modifier }) continue;

                CheckCapture(calculation, modifier, effect.Name, provider);

                if (Read(calculation, modifier, provider, constants, effect.Name) is { } read && !found.Contains(read))
                {
                    found.Add(read);
                }
            }
        }

        return found;
    }

    /// <summary>
    /// Checks the <c>CapturedAttribute</c> of a modifier on a captured attribute against the definitions
    /// <see cref="CalculationCaptures"/> records for the calculation class.
    /// </summary>
    private static void CheckCapture(string calculation, IPropertyHolder modifier, string effect, AbstractFileProvider provider)
    {
        if (Member(PropertyWalk.GetString(modifier, AggregatorTypeField)) == TransientAggregator) return;

        var captured = Captured(PropertyWalk.GetStruct(modifier, CapturedField));

        if (captured.Name is not { Length: > 0 } attribute || attribute == NoName) return;

        CalculationCaptures.Check(calculation, attribute, captured.Source, captured.Snapshot, effect, provider);
    }

    /// <summary>
    /// The modifiers of the effect's executions whose magnitude is <c>SetByCaller</c> with a data tag. The applier sets
    /// the number under that tag on the spec.
    /// </summary>
    public static IReadOnlyList<SetByCallerModifier> SetByCallers(UObject effect, AbstractFileProvider provider)
    {
        if (ClassDefaults.Inherited(effect, ExecutionsField, provider)?.GenericValue is not UScriptArray executions) return [];

        var found = new List<SetByCallerModifier>();

        foreach (var element in executions.Properties)
        {
            if (element?.GenericValue is not FScriptStruct { StructType: IPropertyHolder execution }) continue;
            if (Leaf(PropertyWalk.GetString(execution, ClassField)) is not { } calculation) continue;
            if (PropertyWalk.Get(execution, ModifiersField)?.GenericValue is not UScriptArray modifiers) continue;

            foreach (var entry in modifiers.Properties)
            {
                if (entry?.GenericValue is not FScriptStruct { StructType: IPropertyHolder modifier }) continue;

                if (SetByCaller(calculation, modifier) is { } read && !found.Contains(read)) found.Add(read);
            }
        }

        return found;
    }

    /// <summary>
    /// The modifiers of the effect's executions whose magnitude is a <c>ScalableFloat</c> or a
    /// <c>CustomCalculationClass</c>, in the asset's order. Two equal entries are two modifiers.
    /// </summary>
    public static IReadOnlyList<ExecutionModifier> Stated(
        UObject effect, AbstractFileProvider provider, ConstantsTable constants)
    {
        if (ClassDefaults.Inherited(effect, ExecutionsField, provider)?.GenericValue is not UScriptArray executions) return [];

        var found = new List<ExecutionModifier>();

        foreach (var element in executions.Properties)
        {
            if (element?.GenericValue is not FScriptStruct { StructType: IPropertyHolder execution }) continue;
            if (Leaf(PropertyWalk.GetString(execution, ClassField)) is not { } calculation) continue;
            if (PropertyWalk.Get(execution, ModifiersField)?.GenericValue is not UScriptArray modifiers) continue;

            foreach (var entry in modifiers.Properties)
            {
                if (entry?.GenericValue is not FScriptStruct { StructType: IPropertyHolder modifier }) continue;

                if (Stated(calculation, modifier, provider, constants, effect) is { } read) found.Add(read);
            }
        }

        return found;
    }

    private static ExecutionModifier? Stated(
        string calculation, IPropertyHolder modifier, AbstractFileProvider provider, ConstantsTable constants, UObject effect)
    {
        if (PropertyWalk.GetStruct(modifier, MagnitudeField) is not { } magnitude) return null;
        if (Member(PropertyWalk.GetString(magnitude, CalculationTypeField)) is not { } type) return null;
        if (type is not (ScalableFloatType or CustomType)) return null;
        if (Member(PropertyWalk.GetString(modifier, OpField)) is not { } op) return null;
        if (Aggregated(modifier) is not var (captured, transient)) return null;

        var read = new ExecutionModifier(calculation, op)
        {
            Attribute = captured.Name,
            Transient = transient,
            AttributeSource = captured.Source,
            SourceRequireTags = EffectModifiers.FilterTags(modifier, EffectModifiers.SourceTagsField, EffectModifiers.RequireTagsField),
            SourceIgnoreTags = EffectModifiers.FilterTags(modifier, EffectModifiers.SourceTagsField, EffectModifiers.IgnoreTagsField),
            TargetRequireTags = EffectModifiers.FilterTags(modifier, EffectModifiers.TargetTagsField, EffectModifiers.RequireTagsField),
            TargetIgnoreTags = EffectModifiers.FilterTags(modifier, EffectModifiers.TargetTagsField, EffectModifiers.IgnoreTagsField),
        };

        if (type == CustomType)
        {
            return Leaf(PropertyWalk.GetStruct(magnitude, CustomField) is { } custom
                ? PropertyWalk.GetString(custom, CustomClassField)
                : null) is { } named
                ? Computed(read with { Calculation = named }, magnitude, provider, constants, effect)
                : null;
        }

        if (PropertyWalk.GetStruct(magnitude, ScalableFloatField) is not { } scalable) return null;

        if (Unresolved(scalable, constants) is { } missing) return read with { Row = missing };

        var (value, row, curve) = Scalable(scalable, provider, constants, effect.Name, 0);

        return read with
        {
            Value = value,
            Row = row,
            Curve = curve,
            Ranks = curve is null ? MagnitudeCalculations.ScalableRanks(scalable, constants) : null,
        };
    }

    /// <summary>The tuning row a scalable float names, where no constants table has it.</summary>
    private static string? Unresolved(IPropertyHolder scalable, ConstantsTable constants) =>
        PropertyWalk.GetStruct(scalable, CurveField) is { } handle &&
        PropertyWalk.GetString(handle, RowField) is { } row && row != NoName &&
        (PropertyWalk.GetString(handle, CurveTableField) is not { } table || table == NoName) &&
        constants.Lookup(row).Record?.Value is null
            ? row
            : null;

    private static ExecutionModifier Computed(
        ExecutionModifier read, IPropertyHolder magnitude, AbstractFileProvider provider, ConstantsTable constants, UObject effect)
    {
        var context = EffectContext.For(effect, null);
        var gates = new List<string>();
        var bare = MagnitudeCalculations.Reduced(magnitude, provider, constants, null, gates, context);
        var byTag = new SortedDictionary<string, double>(StringComparer.Ordinal);

        foreach (var gate in gates.Distinct(StringComparer.Ordinal))
        {
            var held = MagnitudeCalculations.Reduced(
                magnitude, provider, constants, new HashSet<string>([gate], StringComparer.Ordinal), null, context);

            if (held.Value is { } value && value != bare.Value) byTag[gate] = value;
        }

        var formula = bare.HasValue ? null : MagnitudeCalculations.Formula(magnitude, provider, constants);

        return read with
        {
            Value = bare.Value,
            ValueLow = bare.Low,
            ValueHigh = bare.High,
            ValuesByTag = byTag.Count == 0 ? null : new Dictionary<string, double>(byTag, StringComparer.Ordinal),
            Formula = formula?.Text,
            ScalesOff = formula?.Attributes,
        };
    }

    /// <summary>The captured attribute or the transient aggregator a modifier applies to; null for one naming neither.</summary>
    private static ((string? Name, string? Source, bool Snapshot) Captured, string? Transient)? Aggregated(IPropertyHolder modifier)
    {
        var transient = Member(PropertyWalk.GetString(modifier, AggregatorTypeField)) == TransientAggregator &&
                        PropertyWalk.GetStruct(modifier, TransientIdentifierField) is { } identifier
            ? PropertyWalk.GetString(identifier, TagNameField)
            : null;
        var captured = transient is null ? Captured(PropertyWalk.GetStruct(modifier, CapturedField)) : default;

        return captured.Name is null && transient is null ? null : (captured, transient);
    }

    private static SetByCallerModifier? SetByCaller(string calculation, IPropertyHolder modifier)
    {
        if (PropertyWalk.GetStruct(modifier, MagnitudeField) is not { } magnitude) return null;
        if (Member(PropertyWalk.GetString(magnitude, CalculationTypeField)) != SetByCallerType) return null;
        if (PropertyWalk.GetStruct(magnitude, SetByCallerField) is not { } byCaller) return null;
        if (PropertyWalk.GetStruct(byCaller, DataTagField) is not { } tag) return null;
        if (PropertyWalk.GetString(tag, TagNameField) is not { } dataTag || dataTag == NoName) return null;
        if (Member(PropertyWalk.GetString(modifier, OpField)) is not { } op) return null;
        if (Aggregated(modifier) is not var (captured, transient)) return null;

        return new SetByCallerModifier(calculation, op, dataTag)
        {
            Attribute = captured.Name,
            Transient = transient,
            AttributeSource = captured.Source,
        };
    }

    private static CalculationModifier? Read(
        string calculation, IPropertyHolder modifier, AbstractFileProvider provider, ConstantsTable constants, string effect)
    {
        if (PropertyWalk.GetStruct(modifier, MagnitudeField) is not { } magnitude) return null;
        if (Member(PropertyWalk.GetString(magnitude, CalculationTypeField)) != AttributeBased) return null;
        if (PropertyWalk.GetStruct(magnitude, AttributeBasedField) is not { } based) return null;
        if (Member(PropertyWalk.GetString(based, AttributeCalculationTypeField)) is { } type && type != AttributeMagnitude) return null;
        if (Captured(PropertyWalk.GetStruct(based, BackingField)) is not { Name: { } backing } capture) return null;
        if (Member(PropertyWalk.GetString(modifier, OpField)) is not { } op) return null;

        var transient = Member(PropertyWalk.GetString(modifier, AggregatorTypeField)) == TransientAggregator &&
                        PropertyWalk.GetStruct(modifier, TransientIdentifierField) is { } identifier
            ? PropertyWalk.GetString(identifier, TagNameField)
            : null;
        var attribute = transient is null ? Captured(PropertyWalk.GetStruct(modifier, CapturedField)).Name : null;

        if (attribute is null && transient is null) return null;

        var coefficient = Scalable(PropertyWalk.GetStruct(based, CoefficientField), provider, constants, effect, 1);
        var pre = Scalable(PropertyWalk.GetStruct(based, PreMultiplyField), provider, constants, effect, 0);
        var post = Scalable(PropertyWalk.GetStruct(based, PostMultiplyField), provider, constants, effect, 0);

        if (pre.Curve is not null || post.Curve is not null)
        {
            throw new InvalidOperationException(
                $"{effect} reads an additive value of an attribute-based calculation modifier from a curve that " +
                "varies with level.");
        }

        return new CalculationModifier(calculation, op, backing)
        {
            Attribute = attribute,
            Transient = transient,
            BackingSource = capture.Source,
            BackingSnapshot = capture.Snapshot ? true : null,
            Row = coefficient.Row,
            Coefficient = coefficient.Value,
            CoefficientCurve = coefficient.Curve,
            PreMultiplyAdditiveValue = pre.Value,
            PostMultiplyAdditiveValue = post.Value,
        };
    }

    private static (string? Name, string? Source, bool Snapshot) Captured(IPropertyHolder? definition)
    {
        if (definition is null) return (null, null, false);

        var name = PropertyWalk.GetStruct(definition, CaptureField) is { } capture
            ? PropertyWalk.GetString(capture, AttributeNameField)
            : null;
        var snapshot = PropertyWalk.Get(definition, SnapshotField)?.GenericValue is true;

        return (name, Member(PropertyWalk.GetString(definition, SourceField)), snapshot);
    }

    /// <summary>
    /// A scalable float's value: its scale times its row. A curve table row whose keys all hold one value reads as that
    /// value, and one whose keys differ is returned as the curve beside the scale.
    /// </summary>
    private static (double Value, string? Row, Curve? Curve) Scalable(
        IPropertyHolder? scalable, AbstractFileProvider provider, ConstantsTable constants, string effect, double absent)
    {
        if (scalable is null) return (absent, null, null);

        var scale = PropertyWalk.AsNumber(PropertyWalk.Get(scalable, ValueField)?.GenericValue) ?? absent;

        if (PropertyWalk.GetStruct(scalable, CurveField) is not { } handle) return (scale, null, null);
        if (PropertyWalk.GetString(handle, RowField) is not { } row || row == NoName) return (scale, null, null);

        if (PropertyWalk.GetString(handle, CurveTableField) is { } table && table != NoName)
        {
            var curve = CurveReader.Read(provider, table, row);
            var values = curve.Points.Select(point => point.Value).Distinct().ToArray();

            return values.Length == 1 ? (Math.Round(scale * values[0], 10), row, null) : (scale, row, curve);
        }

        return constants.Lookup(row).Record?.Value is { } declared
            ? (Math.Round(scale * declared, 10), row, null)
            : throw new InvalidOperationException($"{effect} reads the tuning row {row}, which no constants table has.");
    }

    /// <summary>The member of an enum value written as <c>Enum::Member</c>.</summary>
    private static string? Member(string? value) =>
        value is null ? null : value[(value.LastIndexOf(':') + 1)..];

    /// <summary>The class name of a class path, without the package or the <c>_C</c> suffix.</summary>
    private static string? Leaf(string? path)
    {
        if (path is null) return null;

        var name = path[(path.LastIndexOfAny(['.', '/']) + 1)..];

        return name.EndsWith("_C", StringComparison.Ordinal) ? name[..^2] : name;
    }
}
