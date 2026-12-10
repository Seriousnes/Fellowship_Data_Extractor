using CUE4Parse.FileProvider;
using CUE4Parse.UE4.Assets.Exports;
using CUE4Parse.UE4.Kismet;
using CUE4Parse.UE4.Objects.UObject;

using Fellowship.SDK;

namespace FellowshipExtractor.Extraction;

/// <summary>
/// The quantities multiplied by the source's <c>Expertise</c>. An execution multiplies by <c>1 + Expertise</c> under its
/// preset's <c>ApplySourceExpertiseMultiplier</c>. An absorb effect does under <c>UseAbsorptionMultipliers</c> of its
/// <c>CRAbsorbEffectComponent</c>: the component's active-effect hook 0x1450704A0 passes the member (+0x28) with the
/// absorb magnitude to <c>CrAddOnAbsorbValue</c> 0x1451D8770, and the constructor 0x144ED86F0 stores true. Shipping
/// exe 27271866. A graph does where it reads the attribute into a magnitude.
/// </summary>
public static class ExpertiseScalings
{
    public const string Damage = "Damage";
    public const string Healing = "Healing";
    public const string Absorb = "Absorb";

    private const string Expertise = "Expertise";
    private const string Flag = "ApplySourceExpertiseMultiplier";
    private const string DamageCalculation = "DamageCalculation";
    private const string HealCalculation = "HealCalculation";
    private const string AbsorbComponent = "CRAbsorbEffectComponent";
    private const string MultipliersField = "UseAbsorptionMultipliers";
    private const string CreatureFolder = "/NPC/";
    private const string AttributeRead = "GetFloatAttribute";
    private const string Assignment = "AssignTagSetByCallerMagnitude";
    private const string AbsorbAddition = "CrAddOnAbsorbValue";
    private const string Selecting = "SelectFloat";
    private const int MagnitudeParameter = 2;
    private const int AbsorbParameter = 1;
    private const int MaxDepth = 40;

    private static readonly string[] Dividing = ["Divide_", "SafeDivide"];

    private static readonly string[] Arithmetic =
        ["Multiply_", "Add_", "Subtract_", "FMin", "FMax", "FClamp", "Conv_", "Round", "Abs"];

    /// <summary>Null for an effect with no damage, healing or absorb, and for a creature's effect. Empty for one with no multiplier.</summary>
    public static IReadOnlyList<string>? OfEffect(
        UObject effect,
        string? preset,
        IReadOnlyDictionary<string, EffectCalculationPresetEntry> presets,
        AbstractFileProvider provider)
    {
        if (effect.Owner?.Name.Contains(CreatureFolder, StringComparison.OrdinalIgnoreCase) is true) return null;

        List<string>? scaled = null;

        if (preset is not null && presets.TryGetValue(preset, out var row))
        {
            scaled = [];

            if (row.Flags[Flag])
            {
                var executions = AbilityTaskReads.Executions(effect, provider);

                if (executions.Any(name => name.Contains(DamageCalculation, StringComparison.Ordinal))) scaled.Add(Damage);
                if (executions.Any(name => name.Contains(HealCalculation, StringComparison.Ordinal))) scaled.Add(Healing);
            }
        }

        var component = ClassDefaults.Chain(effect, provider)
            .Select(holder => holder.Owner?.GetExports().FirstOrDefault(export => export.ExportType == AbsorbComponent))
            .FirstOrDefault(export => export is not null);

        if (component is not null)
        {
            scaled ??= [];

            if (PropertyWalk.Get(component, MultipliersField)?.GenericValue is not false) scaled.Add(Absorb);
        }

        return scaled;
    }

    /// <summary>
    /// The magnitudes a Blueprint's graphs compute from <c>Expertise</c>: the leaf of a set-by-caller tag, the member
    /// written, or the function called. A division by it gives none.
    /// </summary>
    public static IReadOnlyList<string> OfGraph(UObject? cdo)
    {
        if (cdo?.Owner is not { } package) return [];

        var found = new List<string>();

        foreach (var body in package.GetExports().OfType<UStruct>())
        {
            if (body.ScriptBytecode is not { Length: > 0 } bytecode) continue;

            for (var at = 0; at < bytecode.Length; at++)
            {
                var (variable, value) = Assigned(bytecode[at]);
                var expression = value ?? bytecode[at];

                if (RowSinks.Invoking(expression) is { } call && RowSinks.Calling(call) is { } called)
                {
                    var parameters = RowSinks.Parameters(call);

                    if (called == Assignment)
                    {
                        if (Reads(bytecode, at, parameters.ElementAtOrDefault(MagnitudeParameter), false, 0) &&
                            SetByCallerDurations.Tag(parameters.ElementAtOrDefault(1), cdo) is { } tag)
                        {
                            found.Add(tag[(tag.LastIndexOf('.') + 1)..]);
                        }

                        continue;
                    }

                    if (called == AbsorbAddition)
                    {
                        if (Reads(bytecode, at, parameters.ElementAtOrDefault(AbsorbParameter), false, 0)) found.Add(Absorb);

                        continue;
                    }

                    if (value is null)
                    {
                        if (parameters.Any(parameter => Reads(bytecode, at, parameter, false, 0))) found.Add(called);

                        continue;
                    }
                }

                if (variable is EX_InstanceVariable && DynamicTextFloats.Name(variable) is { } member &&
                    Reads(bytecode, at, value, false, 0))
                {
                    found.Add(member);
                }
            }
        }

        return [.. found.Distinct(StringComparer.Ordinal)];
    }

    private static (KismetExpression? Variable, KismetExpression? Value) Assigned(KismetExpression statement) => statement switch
    {
        EX_Let let => (let.Variable, let.Assignment),
        EX_LetBase let => (let.Variable, let.Assignment),
        _ => (null, null),
    };

    /// <summary>Whether an expression grows with <c>Expertise</c>.</summary>
    private static bool Reads(KismetExpression[] bytecode, int at, KismetExpression? expression, bool divided, int depth)
    {
        if (expression is null || depth > MaxDepth) return false;

        if (expression is EX_Cast cast) return Reads(bytecode, at, cast.Target, divided, depth + 1);

        if (expression is EX_LocalVariable && DynamicTextFloats.Name(expression) is { } local)
        {
            return Written(bytecode, at, local) is var (write, value) && Reads(bytecode, write, value, divided, depth + 1);
        }

        if (RowSinks.Invoking(expression) is not { } call || RowSinks.Calling(call) is not { } called) return false;

        var parameters = RowSinks.Parameters(call);

        if (called == AttributeRead)
        {
            return !divided && parameters.OfType<EX_StructConst>()
                .SelectMany(constant => constant.Properties.OfType<EX_StringConst>())
                .Any(text => text.Value == Expertise);
        }

        if (Dividing.Any(prefix => called.StartsWith(prefix, StringComparison.Ordinal)))
        {
            return Reads(bytecode, at, parameters.ElementAtOrDefault(0), divided, depth + 1) ||
                   Reads(bytecode, at, parameters.ElementAtOrDefault(1), !divided, depth + 1);
        }

        if (called == Selecting) return parameters.Take(2).Any(parameter => Reads(bytecode, at, parameter, divided, depth + 1));

        return Arithmetic.Any(prefix => called.StartsWith(prefix, StringComparison.Ordinal)) &&
               parameters.Any(parameter => Reads(bytecode, at, parameter, divided, depth + 1));
    }

    /// <summary>The write of a local nearest before a statement, or the first after it where none precedes.</summary>
    private static (int At, KismetExpression Value)? Written(KismetExpression[] bytecode, int at, string name)
    {
        (int, KismetExpression)? after = null;

        for (var index = at - 1; index >= 0; index--)
        {
            if (Writes(bytecode[index]) is { } value) return (index, value);
        }

        for (var index = at + 1; index < bytecode.Length && after is null; index++)
        {
            if (Writes(bytecode[index]) is { } value) after = (index, value);
        }

        return after;

        KismetExpression? Writes(KismetExpression statement) =>
            Assigned(statement) is ({ } variable, { } value) && DynamicTextFloats.Name(variable) == name ? value : null;
    }
}
