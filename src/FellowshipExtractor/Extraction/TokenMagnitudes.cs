using CUE4Parse.FileProvider;
using CUE4Parse.MappingsProvider;
using CUE4Parse.UE4.Assets.Exports;

using Fellowship.SDK.Models;

namespace FellowshipExtractor.Extraction;

public sealed class TokenMagnitudes(
    AbstractFileProvider provider,
    ConstantsTable constants,
    TypeMappings mappings,
    HeroNames heroes,
    Func<string, IEnumerable<UObject>> appliers,
    Func<string, UObject, string?> printed)
{
    public const string PresetCalculation = "PresetCalculation";
    public const string Duration = "Duration";
    public const string RemainingDuration = "RemainingDuration";
    public const string Period = "Period";
    public const string Magnitude = "Magnitude";

    private const string AttributeCalculation = "AttributeCalculation";
    private const string CalculationClass = "ModMagnitudeCalc";
    private const string SourceFunction = "CustomSourceFunction";
    private const string DisplayName = "DisplayName";
    private const string CalculateBaseMagnitude = "CalculateBaseMagnitude";
    private const string FormattedNumber = "ArgumentValueDouble";
    private const string Returned = "ReturnValue";
    private const string ClassSuffix = "_C";
    private const string ModDescriptorPrefix = "ModDesc";

    private static readonly Dictionary<string, string> OpPrints = new(StringComparer.Ordinal)
    {
        ["Additive"] = "AddBase",
        ["AddFinal"] = "AddFinal",
        ["Multiplicitive"] = "MultiplyAdditive",
        ["MultiplyCompound"] = "MultiplyCompound",
    };

    public Placeholder? Of(Placeholder placeholder, UObject? owner) => placeholder.Token switch
    {
        { Type: AttributeCalculation, Attribute: { Length: > 0 } attribute } token =>
            Modified(placeholder, token, attribute, owner),
        { Type: CalculationClass, CalculationClass: { } path } token => Calculated(placeholder, token, path, owner),
        { Type: SourceFunction, SourceFunction: { } function, Object: { } path } =>
            Sourced(placeholder, function, path, owner),
        { Type: PresetCalculation, Calculation: DisplayName, Object: { } path } => Named(placeholder, path),
        { Type: Magnitude, MagnitudeRow: { } row } token when owner is not null && constants.Lookup(row).Record is null =>
            Renamed(placeholder, token, row, owner),
        _ => null,
    };

    public Placeholder? ByHero(Placeholder placeholder, UObject ability, int identifier, UObject? owner)
    {
        var byHero = new SortedDictionary<string, double>(StringComparer.Ordinal);

        foreach (var tag in HeroTextFloats.Heroes(ability))
        {
            if (heroes.Shipped(tag) is not { } hero) continue;
            if (HeroTextFloats.Read(ability, identifier, tag, constants) is { } value) byHero[hero] = Math.Round(value, 10);
        }

        var distinct = byHero.Values.Distinct().ToArray();

        if (distinct.Length == 0) return null;
        if (distinct is [var only]) return placeholder with { Value = only };

        var own = owner is null
            ? []
            : Modifiers(owner)
                .Select(modifier => modifier.Value)
                .OfType<double>()
                .SelectMany(value => new[] { value, Math.Round(1 - value, 10) })
                .ToHashSet();

        return distinct.Where(own.Contains).ToArray() is [var stated]
            ? placeholder with { Value = stated }
            : placeholder with { ValueByHero = byHero };
    }

    private Placeholder? Modified(Placeholder placeholder, DynamicTextToken token, string attribute, UObject? owner)
    {
        var effect = token.Object is { } path ? ClassDefaults.Load(path, provider) : owner;

        if (effect is null || Printed(placeholder, token, Single(effect, attribute)) is not { } printed) return null;

        return owner is not null && ClassName(effect) == ClassName(owner)
            ? printed with { CountedStack = Counted(owner, [attribute]) }
            : printed;
    }

    private Placeholder? Renamed(Placeholder placeholder, DynamicTextToken token, string row, UObject owner)
    {
        if (row.LastIndexOf('.') is not (> 0 and var at)) return null;

        var (scope, leaf) = (row[..(at + 1)], row[(at + 1)..]);

        var modifiers = Modifiers(owner)
            .Where(modifier =>
                modifier.Row is { } named &&
                named.StartsWith(scope, StringComparison.Ordinal) &&
                named.EndsWith(leaf, StringComparison.Ordinal))
            .ToArray();

        return modifiers is [var only] ? Printed(placeholder with { Constants = null }, token, only) : null;
    }

    private static Placeholder? Printed(Placeholder placeholder, DynamicTextToken token, EffectModifier? modifier)
    {
        if (modifier is not { Value: { } value, Op: { } op }) return null;

        var multiplies = GameplayEffects.MultiplyingOps.Contains(op, StringComparer.Ordinal);

        return placeholder with
        {
            Value = token.InvertValue && !multiplies ? -value : value,
            Ranks = modifier.Ranks is { Count: > 1 } ranks && !token.InvertValue ? ranks : null,
            Multiplies = multiplies ? true : null,
            Format = token.InvertValue && multiplies ? Reductions.Format : null,
            ModDescriptor = token.ShowModDescriptor ? ModDescriptorPrefix + OpPrints[op] : null,
        };
    }

    private EffectModifier? Single(UObject effect, string attribute)
    {
        var on = Modifiers(effect).Where(modifier => modifier.Attribute == attribute && modifier.Op is not null).ToArray();
        var ungated = on
            .Where(modifier => modifier is { SourceRequireTags: null, TargetRequireTags: null })
            .ToArray();

        return (ungated.Length > 0 ? ungated : on) is [var modifier] ? modifier : null;
    }

    private IReadOnlyList<EffectModifier> Modifiers(UObject effect)
    {
        foreach (var holder in ClassDefaults.Chain(effect, provider))
        {
            var modifiers = EffectModifiers.Of(holder, provider, constants, mappings, null).Modifiers;

            if (modifiers.Any(modifier => modifier.Op is not null))
            {
                return
                [
                    .. modifiers.Select(modifier => modifier is { Value: null, SetByCaller: { } tag }
                        ? modifier with { Value = Supplied(effect, tag) }
                        : modifier),
                ];
            }
        }

        return [];
    }

    private double? Supplied(UObject effect, string tag)
    {
        if (ClassName(effect) is not { } name) return null;

        return appliers(name)
            .Select(ability => SetByCallerScalings.Supplied(ability, tag, name, constants, provider))
            .FirstOrDefault(value => value is not null);
    }

    /// <summary>
    /// The stack with the count in the set-by-caller modifiers of <paramref name="effect"/> on
    /// <paramref name="attributes"/>.
    /// </summary>
    private CountedStack? Counted(UObject? effect, IReadOnlyCollection<string> attributes)
    {
        if (effect is null || ClassName(effect) is not { } name) return null;

        var counted = attributes
            .Distinct(StringComparer.Ordinal)
            .Select(attribute => Single(effect, attribute)?.SetByCaller)
            .OfType<string>()
            .SelectMany(tag => appliers(name)
                .Select(ability => SetByCallerScalings.StackCounted(ability, tag, name, constants, provider)))
            .OfType<CountedStack>()
            .Distinct()
            .ToArray();

        return counted is [var only] ? only : null;
    }

    /// <summary>
    /// The calculation class's magnitude for the spec of the token's <c>Object</c>, or of <paramref name="owner"/> where
    /// the token names no object.
    /// </summary>
    private Placeholder? Calculated(Placeholder placeholder, DynamicTextToken token, string path, UObject? owner)
    {
        if (ClassDefaults.Load(path, provider) is not { } calculation) return null;

        var effect = token.Object is { } named ? ClassDefaults.Load(named, provider) : owner;

        if (BareStateWalk.Compiled(calculation, CalculateBaseMagnitude) is not { ScriptBytecode.Length: > 0 } body) return null;

        var read = new List<string>();
        var walk = new BareStateWalk(body, calculation, constants, null) { Effect = Context(effect, read) };

        if (walk.Answer() is not { } value) return null;

        var answer = Math.Round(value, 10);

        return placeholder with
        {
            Value = answer,
            Ranks = walk.Read is [var row] && constants.Lookup(row).Record?.Ranks is { Length: > 1 } ranks && ranks[0] == answer
                ? ranks
                : null,
            CountedStack = token.Object is null ? Counted(owner, read) : null,
        };
    }

    private Placeholder? Sourced(Placeholder placeholder, string function, string path, UObject? owner)
    {
        if (ClassDefaults.Load(path, provider) is not { } source) return null;
        if (BareStateWalk.Compiled(source, function) is not { ScriptBytecode.Length: > 0 } body) return null;

        var read = new List<string>();
        var walk = new BareStateWalk(body, source, constants, null) { Effect = Context(owner, read) };

        foreach (var _ in walk.Statements()) { }

        if (placeholder.Percent is true)
        {
            return walk.Held(FormattedNumber) is { } share
                ? placeholder with { Value = Math.Round(share / 100, 10), CountedStack = Counted(owner, read) }
                : null;
        }

        return (walk.Held(FormattedNumber) ?? walk.Held(Returned)) is { } value
            ? placeholder with { Value = Math.Round(value, 10), CountedStack = Counted(owner, read) }
            : null;
    }

    private Placeholder? Named(Placeholder placeholder, string path) =>
        ClassDefaults.Load(path, provider) is { } asset &&
        ClassName(asset) is { } name &&
        printed(name, asset) is { } text
            ? placeholder with { Text = text }
            : null;

    private EffectContext? Context(UObject? effect, ICollection<string> read) =>
        effect is null
            ? null
            : EffectContext.For(effect, null) is { } context
                ? context with
                {
                    Modifier = attribute =>
                    {
                        read.Add(attribute);

                        return Single(effect, attribute)?.Value;
                    },
                }
                : null;

    private static string? ClassName(UObject asset) =>
        asset.Class?.Name.Text is { } name
            ? name.EndsWith(ClassSuffix, StringComparison.Ordinal) ? name[..^ClassSuffix.Length] : name
            : null;
}
