namespace Fellowship.SDK.Models;

/// <summary>
/// A modifier an effect's execution applies for that execution alone, with a magnitude stated in the build: a
/// <c>ScalableFloat</c>, or a <c>CustomCalculationClass</c> naming <see cref="Calculation"/>. <see cref="Op"/>
/// applies it to <see cref="Attribute"/> or to the <see cref="Transient"/> aggregator. The modifiers of one attribute
/// evaluate as <c>(base + sum of Additive) × (1 + sum of (Multiplicitive − 1)) ÷ (1 + sum of (Division − 1)) ×
/// product of MultiplyCompound + sum of AddFinal</c>, and an <c>Override</c> is the result alone. Culling Strike
/// multiplies <c>DamageScale</c> by 1.1 under <c>CustomGrantedTags.Ink.CostReductionBuff.SelfBuff</c>.
/// </summary>
/// <param name="Execution">The execution calculation class, such as <c>CRStrengthDamageCalculation</c>.</param>
/// <param name="Op">The modifier op, such as <c>Multiplicitive</c>.</param>
public sealed record ExecutionModifier(string Execution, string Op)
{
    /// <summary>The captured attribute the modifier applies to.</summary>
    public string? Attribute { get; init; }

    /// <summary>The transient aggregator tag the modifier applies to.</summary>
    public string? Transient { get; init; }

    /// <summary><c>Source</c> or <c>Target</c>: whose <see cref="Attribute"/> is captured.</summary>
    public string? AttributeSource { get; init; }

    /// <summary>The tuning row or curve table row a <c>ScalableFloat</c> magnitude reads, absent for a literal.</summary>
    public string? Row { get; init; }

    /// <summary>
    /// The magnitude: at rank 1 for one with <see cref="Ranks"/>, the scale of one with a <see cref="Curve"/>, and the
    /// answer of <see cref="Calculation"/> with none of the tags it tests. Null where that answer depends on the hit, and
    /// where no tuning table of the build has <see cref="Row"/>.
    /// </summary>
    public double? Value { get; init; }

    /// <summary>The magnitude at each rank, from rank 1.</summary>
    public IReadOnlyList<double>? Ranks { get; init; }

    /// <summary>The curve table row <see cref="Value"/> is multiplied by, where the row's value varies with level.</summary>
    public Curve? Curve { get; init; }

    public double? ValueLow { get; init; }

    public double? ValueHigh { get; init; }

    /// <summary>The magnitude calculation class of a <c>CustomCalculationClass</c> magnitude.</summary>
    public string? Calculation { get; init; }

    /// <summary>The answer of <see cref="Calculation"/> with one tag it tests, for each tag whose answer differs from <see cref="Value"/>.</summary>
    public IReadOnlyDictionary<string, double>? ValuesByTag { get; init; }

    /// <summary>The arithmetic of <see cref="Calculation"/> in the attributes of <see cref="ScalesOff"/>, where it has no one value.</summary>
    public string? Formula { get; init; }

    public IReadOnlyList<string>? ScalesOff { get; init; }

    /// <summary>The modifier's <c>SourceTags.RequireTags</c>: tags the source needs for the modifier to count.</summary>
    public IReadOnlyList<string>? SourceRequireTags { get; init; }

    /// <summary>The modifier's <c>SourceTags.IgnoreTags</c>: a source with any of them leaves the modifier out.</summary>
    public IReadOnlyList<string>? SourceIgnoreTags { get; init; }

    /// <summary>The modifier's <c>TargetTags.RequireTags</c>: tags the target needs for the modifier to count.</summary>
    public IReadOnlyList<string>? TargetRequireTags { get; init; }

    /// <summary>The modifier's <c>TargetTags.IgnoreTags</c>: a target with any of them leaves the modifier out.</summary>
    public IReadOnlyList<string>? TargetIgnoreTags { get; init; }
}
