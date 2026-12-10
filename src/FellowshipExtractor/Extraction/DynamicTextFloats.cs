using CUE4Parse.UE4.Assets.Exports;
using CUE4Parse.UE4.Kismet;
using CUE4Parse.UE4.Objects.UObject;

namespace FellowshipExtractor.Extraction;

public sealed record DynamicTextTerm(string Attribute, double Coefficient);

public sealed record DynamicTextReading
{
    public required double Coefficient { get; init; }

    public string? Attribute { get; init; }

    public bool ScalesWithExpertise { get; init; }

    public IReadOnlyList<DynamicTextTerm>? Terms { get; init; }

    public double? Addend { get; init; }

    public double? Spread { get; init; }

    public bool ScalesWithHaste { get; init; }

    /// <summary>The most of <see cref="Attribute"/> the coefficient multiplies.</summary>
    public double? Ceiling { get; init; }

    public bool IsNumber => Attribute is null && Terms is null && !ScalesWithExpertise;
}

internal sealed record DynamicTextBranch(
    KismetExpression Returned,
    IReadOnlyDictionary<string, KismetExpression> Locals,
    IReadOnlySet<string> Unity,
    bool Haste);

public sealed class DynamicTextFloatBody
{
    public static readonly DynamicTextFloatBody Empty = new([]);

    private readonly KismetExpression[] _bytecode;

    private readonly UObject? _ability;

    internal DynamicTextFloatBody(KismetExpression[] bytecode, UObject? ability = null) =>
        (_bytecode, _ability) = (bytecode, ability);

    public DynamicTextReading? Read(
        int identifier,
        Func<string, double?> scalable,
        Func<string, string, double?>? referenced = null,
        Func<string, double?>? rows = null)
    {
        if (DynamicTextFloats.Branch(_bytecode, identifier) is not { } branch) return null;

        var reader = new DynamicTextArithmetic(branch.Locals, identifier, scalable, referenced)
        {
            Unity = branch.Unity,
            Rows = rows,
            Ability = _ability,
        };

        return reader.Of(branch.Returned) is not { } value
            ? null
            : DynamicTextArithmetic.Published(value) with { ScalesWithHaste = branch.Haste };
    }
}

public static class DynamicTextRanges
{
    private const string Function = "ResolveDynamicTextFloatRange";
    private const string Minimum = "MinValue";
    private const string Maximum = "MaxValue";

    public static DynamicTextReading? For(
        UObject cdo,
        int identifier,
        Func<string, double?> scalable,
        Func<string, string, double?>? referenced = null)
    {
        if (DynamicTextFloats.Body(cdo, Function) is not { Length: > 0 } bytecode) return null;

        var locals = new Dictionary<string, KismetExpression>(StringComparer.Ordinal);
        KismetExpression? low = null, high = null;

        foreach (var statement in bytecode)
        {
            if (DynamicTextFloats.Assigned(statement) is not var (variable, assignment)) continue;
            if (DynamicTextFloats.Name(variable) is not { } name) continue;

            if (name == Minimum) low = assignment;
            else if (name == Maximum) high = assignment;
            else locals[name] = assignment;
        }

        if (low is null || high is null) return null;

        var reader = new DynamicTextArithmetic(locals, identifier, scalable, referenced);

        if (reader.Of(low) is not { } least || reader.Of(high) is not { } most) return null;
        if (!string.Equals(least.Attribute, most.Attribute, StringComparison.Ordinal)) return null;
        if (!DynamicTextArithmetic.Same(least.Bracket, most.Bracket)) return null;

        var middle = (least.Scale + most.Scale) / 2;
        if (middle == 0) return null;

        var spread = (most.Scale - least.Scale) / middle;

        return DynamicTextArithmetic.Published(least with { Scale = middle }) with
        {
            Spread = spread > 0 ? Math.Round(spread, 10) : null,
        };
    }
}

internal sealed record DynamicTextBracket(double Constant, IReadOnlyDictionary<string, double> Parts);

internal sealed record DynamicTextValue(double Scale, string? Attribute, DynamicTextBracket? Bracket)
{
    /// <summary>The most of the attribute the scale multiplies, from an <c>FMin</c>.</summary>
    public double? Ceiling { get; init; }
}

internal sealed class DynamicTextArithmetic(
    IReadOnlyDictionary<string, KismetExpression> locals,
    int identifier,
    Func<string, double?> scalable,
    Func<string, string, double?>? referenced = null)
{
    private const string Expertise = "Expertise";
    private const string ScalableRead = "GetScalableFloat";
    private const string AttributeRead = "GetFloatAttribute";
    private const string BaseAttributeRead = "GetFloatAttributeBase";
    private const string Select = "SelectFloat";
    private const string Convert = "Conv_";
    private const string Multiply = "Multiply_";
    private const string Divide = "Divide_";
    private const string Add = "Add_";
    private const string Subtract = "Subtract_";
    private const string StackCount = "GetActiveGameplayEffectStackCount";
    private const string DefaultObject = "GetDefaultObject";
    private const int Digits = 10;

    private static readonly string[] Rounding = ["Round", "FTrunc", "FCeil", "FFloor"];

    public IReadOnlySet<string> Unity { get; init; } = new HashSet<string>();

    /// <summary>The attribute at each index of a calculation's <c>RelevantAttributesToCapture</c>.</summary>
    public IReadOnlyList<string?> Captures { get; init; } = [];

    /// <summary>
    /// A constants row's number. Set, it reads a scalable float a local holds as a literal, as a custom calculation
    /// declares <c>MaxToughnessTotalSecondaryStatModifier</c>.
    /// </summary>
    public Func<string, double?>? Rows { get; init; }

    public UObject? Ability { get; init; }

    private const string CaptureRead = "GetCapturedAttribute";
    private const string SafeDivide = "SafeDivide";
    private const string Power = "MultiplyMultiply_FloatFloat";
    private const string Minimum = "FMin";
    private const string OutputPrefix = "CallFunc_";

    private static readonly Dictionary<string, DynamicTextValue> CharacterReads = new(StringComparer.Ordinal)
    {
        ["GetMaxHealth"] = new(1, "MaxHealth", null),
        ["GetPrimaryAttributeValue"] = new(1, "PrimaryAttribute", null),
        ["GetCurrentDungeonDifficulty"] = new(0, null, null),
    };

    public DynamicTextValue? Of(KismetExpression? expression, int depth = 0)
    {
        if (expression is null || depth > 32) return null;

        switch (expression)
        {
            case EX_DoubleConst value: return Number(value.Value);
            case EX_FloatConst value: return Number(value.Value);
            case EX_IntConst value: return Number(value.Value);

            case EX_Cast cast: return Of(cast.Target, depth + 1);

            case EX_LocalVariable or EX_LocalOutVariable
                when DynamicTextFloats.Name(expression) is { } scaler && Unity.Contains(scaler):
                return Number(1);

            case EX_LocalVariable or EX_LocalOutVariable or EX_InstanceVariable
                when DynamicTextFloats.Name(expression) is { } name && locals.TryGetValue(name, out var bound):
                return Of(bound, depth + 1);

            case EX_LocalVariable when DynamicTextFloats.Name(expression) is { } output &&
                                       output.StartsWith(OutputPrefix, StringComparison.Ordinal):
                return Output(output, depth);

            case EX_SwitchValue chosen: return Of(Case(chosen), depth + 1);

            case EX_CallMath call: return Called(call, depth);
        }

        if (DynamicTextFloats.FunctionName(expression) is not { } invoked) return null;
        if (CharacterReads.TryGetValue(invoked, out var read)) return read;

        return Ability is { } ability &&
               DynamicTextFloats.Body(ability, invoked) is { Length: > 0 } body &&
               DynamicTextFloats.Branch(body, identifier) is { } branch
            ? Inside(branch.Locals).Of(branch.Returned, depth + 1)
            : null;
    }

    private DynamicTextValue? Output(string local, int depth)
    {
        foreach (var export in Ability?.Owner?.GetExports() ?? [])
        {
            if (export is not UStruct { ScriptBytecode: { Length: > 0 } bytecode }) continue;

            var prefix = $"{OutputPrefix}{export.Name.Replace(' ', '_')}_";
            if (!local.StartsWith(prefix, StringComparison.Ordinal)) continue;

            var assigned = new Dictionary<string, KismetExpression>(StringComparer.Ordinal);

            foreach (var statement in bytecode)
            {
                if (DynamicTextFloats.Assigned(statement) is var (variable, value) &&
                    DynamicTextFloats.Name(variable) is { } name)
                {
                    assigned[name] = value;
                }
            }

            var output = assigned.Keys.FirstOrDefault(
                name => name.Replace(' ', '_').Equals(local[prefix.Length..], StringComparison.Ordinal));

            if (output is not null) return Inside(assigned).Of(assigned[output], depth + 1);
        }

        return null;
    }

    private DynamicTextArithmetic Inside(IReadOnlyDictionary<string, KismetExpression> assigned) =>
        new(assigned, identifier, scalable, referenced) { Rows = Rows, Ability = Ability };

    public static bool Same(DynamicTextBracket? first, DynamicTextBracket? second)
    {
        if (first is null || second is null) return first is null && second is null;
        if (first.Constant != second.Constant) return false;
        if (first.Parts.Count != second.Parts.Count) return false;

        foreach (var (attribute, coefficient) in first.Parts)
        {
            if (!second.Parts.TryGetValue(attribute, out var other) || other != coefficient) return false;
        }

        return true;
    }

    public static DynamicTextReading Published(DynamicTextValue value)
    {
        var reading = new DynamicTextReading
        {
            Coefficient = Math.Round(value.Scale, Digits),
            Attribute = value.Attribute,
            Ceiling = value.Ceiling is { } ceiling ? Math.Round(ceiling, Digits) : null,
        };

        if (value.Bracket is not { } bracket) return reading;

        if (bracket.Constant == 1 &&
            bracket.Parts.Count == 1 &&
            bracket.Parts.TryGetValue(Expertise, out var unity) &&
            unity == 1)
        {
            return reading with { ScalesWithExpertise = true };
        }

        return reading with
        {
            Terms =
            [
                .. bracket.Parts
                    .OrderBy(part => part.Key, StringComparer.Ordinal)
                    .Select(part => new DynamicTextTerm(part.Key, Math.Round(part.Value, Digits))),
            ],
            Addend = Math.Round(bracket.Constant, Digits),
        };
    }

    private static DynamicTextValue Number(double value) => new(value, null, null);

    private KismetExpression? Case(EX_SwitchValue chosen)
    {
        foreach (var branch in chosen.Cases)
        {
            if (branch.CaseIndexValueTerm is EX_IntConst index && index.Value == identifier)
            {
                return branch.CaseTerm;
            }
        }

        return null;
    }

    private DynamicTextValue? Called(EX_CallMath call, int depth)
    {
        var function = call.StackNode.Name;

        if (function.StartsWith(ScalableRead, StringComparison.Ordinal))
        {
            var argument = call.Parameters.FirstOrDefault();

            if (Across(argument, depth) is { } borrowed) return borrowed;
            if (Literal(argument) is { } literal) return Number(literal);

            return Property(argument, depth) is { } property && scalable(property) is { } value
                ? Number(value)
                : null;
        }

        if (function.Equals(CaptureRead, StringComparison.Ordinal))
        {
            return call.Parameters.ElementAtOrDefault(1) is EX_ArrayGetByRef { ArrayIndex: EX_IntConst index } &&
                   Captures.ElementAtOrDefault(index.Value) is { Length: > 0 } captured
                ? new DynamicTextValue(1, captured, null)
                : null;
        }

        if (function.Equals(AttributeRead, StringComparison.Ordinal) ||
            function.Equals(BaseAttributeRead, StringComparison.Ordinal))
        {
            return Attribute(call) is { } attribute ? new DynamicTextValue(1, attribute, null) : null;
        }

        if (function.Equals(StackCount, StringComparison.Ordinal)) return Number(0);

        if (function.StartsWith(Convert, StringComparison.Ordinal) ||
            Array.Exists(Rounding, name => function.Equals(name, StringComparison.Ordinal)))
        {
            return Of(call.Parameters.FirstOrDefault(), depth + 1);
        }

        if (function.StartsWith(Multiply, StringComparison.Ordinal))
        {
            return Multiplied(Of(call.Parameters.ElementAtOrDefault(0), depth + 1),
                              Of(call.Parameters.ElementAtOrDefault(1), depth + 1));
        }

        if (function.Equals(Minimum, StringComparison.Ordinal))
        {
            return Of(call.Parameters.ElementAtOrDefault(0), depth + 1) is { Attribute: not null, Scale: > 0 } scaled &&
                   Of(call.Parameters.ElementAtOrDefault(1), depth + 1) is { Attribute: null, Bracket: null } cap
                ? scaled with { Ceiling = Math.Min(scaled.Ceiling ?? double.PositiveInfinity, cap.Scale / scaled.Scale) }
                : null;
        }

        if (function.Equals(Power, StringComparison.Ordinal))
        {
            return Of(call.Parameters.ElementAtOrDefault(0), depth + 1) is { Attribute: null, Bracket: null } value &&
                   Of(call.Parameters.ElementAtOrDefault(1), depth + 1) is { Attribute: null, Bracket: null } exponent
                ? Number(Math.Pow(value.Scale, exponent.Scale))
                : null;
        }

        if (function.StartsWith(Divide, StringComparison.Ordinal) || function.Equals(SafeDivide, StringComparison.Ordinal))
        {
            return Divided(Of(call.Parameters.ElementAtOrDefault(0), depth + 1),
                           Of(call.Parameters.ElementAtOrDefault(1), depth + 1));
        }

        if (function.StartsWith(Add, StringComparison.Ordinal))
        {
            return Combined(Of(call.Parameters.ElementAtOrDefault(0), depth + 1),
                            Of(call.Parameters.ElementAtOrDefault(1), depth + 1), 1);
        }

        if (function.StartsWith(Subtract, StringComparison.Ordinal))
        {
            return Combined(Of(call.Parameters.ElementAtOrDefault(0), depth + 1),
                            Of(call.Parameters.ElementAtOrDefault(1), depth + 1), -1);
        }

        if (function.Equals(Select, StringComparison.Ordinal))
        {
            return Of(call.Parameters.ElementAtOrDefault(1), depth + 1);
        }

        return null;
    }

    private double? Literal(KismetExpression? argument)
    {
        if (Rows is null) return null;
        if (argument is not EX_LocalVariable || DynamicTextFloats.Name(argument) is not { } local) return null;
        if (!locals.TryGetValue(local, out var bound)) return null;
        if (bound is not EX_StructConst { Struct.Name: ScalableStruct } held) return null;

        var multiplier = held.Properties.ElementAtOrDefault(0) switch
        {
            EX_FloatConst value => value.Value,
            EX_DoubleConst value => value.Value,
            _ => (double?)null,
        };

        if (multiplier is null) return null;

        var row = held.Properties.ElementAtOrDefault(1) is EX_StructConst handle
            ? handle.Properties.OfType<EX_NameConst>().Select(name => name.Value.Text).FirstOrDefault()
            : null;

        if (row is null || row.Equals("None", StringComparison.Ordinal)) return multiplier;

        return Rows(row) is { } stated ? multiplier * stated : null;
    }

    private const string ScalableStruct = "ScalableFloat";

    private string? Property(KismetExpression? argument, int depth)
    {
        if (argument is null || depth > 32) return null;

        return argument switch
        {
            EX_Cast cast => Property(cast.Target, depth + 1),
            EX_SwitchValue chosen => Property(Case(chosen), depth + 1),
            EX_CallMath call when call.Parameters.Length == 1 => Property(call.Parameters[0], depth + 1),
            _ => DynamicTextFloats.Name(argument),
        };
    }

    private DynamicTextValue? Across(KismetExpression? argument, int depth)
    {
        if (referenced is null) return null;
        if (Unwrapped(argument, depth) is not EX_Context context) return null;
        if (DynamicTextFloats.Name(context.ContextExpression) is not { } property) return null;
        if (Holder(context.ObjectExpression, depth) is not { } holder) return null;

        return referenced(holder, property) is { } value ? Number(value) : null;
    }

    private KismetExpression? Unwrapped(KismetExpression? expression, int depth) =>
        expression is null || depth > 32
            ? null
            : expression switch
            {
                EX_Cast cast => Unwrapped(cast.Target, depth + 1),
                EX_SwitchValue chosen => Unwrapped(Case(chosen), depth + 1),
                _ => expression,
            };

    private string? Holder(KismetExpression? expression, int depth)
    {
        if (expression is null || depth > 32) return null;

        if (expression is EX_LocalVariable or EX_LocalOutVariable or EX_InstanceVariable &&
            DynamicTextFloats.Name(expression) is { } local &&
            locals.TryGetValue(local, out var bound))
        {
            return Holder(bound, depth + 1);
        }

        return expression is EX_CallMath { StackNode.Name: DefaultObject } call
            ? DynamicTextFloats.Name(call.Parameters.FirstOrDefault())
            : null;
    }

    private static string? Attribute(EX_CallMath call)
    {
        foreach (var parameter in call.Parameters)
        {
            if (parameter is not EX_StructConst holder) continue;

            foreach (var member in holder.Properties)
            {
                if (member is EX_StringConst named) return named.Value;
            }
        }

        return null;
    }

    private static DynamicTextBracket? Linear(DynamicTextValue value)
    {
        if (value.Attribute is not null)
        {
            return value.Bracket is not null || value.Ceiling is not null
                ? null
                : new DynamicTextBracket(
                    0,
                    new Dictionary<string, double>(StringComparer.Ordinal) { [value.Attribute] = value.Scale });
        }

        if (value.Bracket is not { } bracket)
        {
            return new DynamicTextBracket(value.Scale, new Dictionary<string, double>(StringComparer.Ordinal));
        }

        var parts = new Dictionary<string, double>(StringComparer.Ordinal);

        foreach (var (attribute, coefficient) in bracket.Parts) parts[attribute] = coefficient * value.Scale;

        return new DynamicTextBracket(bracket.Constant * value.Scale, parts);
    }

    private static DynamicTextValue Collapsed(DynamicTextBracket bracket)
    {
        if (bracket.Parts.Count == 0) return Number(bracket.Constant);

        if (bracket.Constant == 0 && bracket.Parts.Count == 1)
        {
            var (attribute, coefficient) = bracket.Parts.First();
            return new DynamicTextValue(coefficient, attribute, null);
        }

        return new DynamicTextValue(1, null, bracket);
    }

    private static DynamicTextValue? Combined(DynamicTextValue? first, DynamicTextValue? second, double sign)
    {
        if (first is not { } a || second is not { } b) return null;
        if (Linear(a) is not { } left || Linear(b) is not { } right) return null;

        var parts = new Dictionary<string, double>(left.Parts, StringComparer.Ordinal);

        foreach (var (attribute, coefficient) in right.Parts)
        {
            var added = parts.GetValueOrDefault(attribute) + (sign * coefficient);

            if (added == 0) parts.Remove(attribute);
            else parts[attribute] = added;
        }

        return Collapsed(new DynamicTextBracket(left.Constant + (sign * right.Constant), parts));
    }

    private static DynamicTextValue? Multiplied(DynamicTextValue? first, DynamicTextValue? second)
    {
        if (first is not { } a || second is not { } b) return null;

        if (a is { Attribute: null, Bracket: null }) return Scaled(b, a.Scale);
        if (b is { Attribute: null, Bracket: null }) return Scaled(a, b.Scale);

        if (a.Attribute is not null && b.Attribute is not null) return null;
        if (a.Bracket is not null && b.Bracket is not null) return null;

        return new DynamicTextValue(a.Scale * b.Scale, a.Attribute ?? b.Attribute, a.Bracket ?? b.Bracket)
        {
            Ceiling = a.Ceiling ?? b.Ceiling,
        };
    }

    private static DynamicTextValue? Divided(DynamicTextValue? first, DynamicTextValue? second) =>
        first is { } a && second is { Attribute: null, Bracket: null, Scale: not 0 } b
            ? Scaled(a, 1 / b.Scale)
            : null;

    private static DynamicTextValue Scaled(DynamicTextValue value, double factor) =>
        value with { Scale = value.Scale * factor };
}

public static class DynamicTextFloats
{
    private const string Function = "ResolveDynamicTextFloat";
    private const string HasteScaler = "GetDefaultTimingScalerBasedOnHaste";
    private const string ScalerOutput = $"CallFunc_{HasteScaler}";
    private const string Returned = "ReturnValue";
    private const string IdentifierField = "AbilityDynamicTextFloatIdentifier";
    private const string NotEqual = "NotEqual_IntInt";
    private const string Equal = "EqualEqual_IntInt";
    private const string Negation = "Not_PreBool";
    private const string PinnacleTierTest = "CheckPinnacleTier";
    private const int MaxSteps = 512;

    public static DynamicTextFloatBody Of(UObject cdo) =>
        Body(cdo) is { Length: > 0 } bytecode ? new DynamicTextFloatBody(bytecode, cdo) : DynamicTextFloatBody.Empty;

    internal static DynamicTextBranch? Branch(KismetExpression[] bytecode, int identifier)
    {
        var at = new Dictionary<int, int>();
        for (var index = 0; index < bytecode.Length; index++) at[bytecode[index].StatementIndex] = index;

        var locals = new Dictionary<string, KismetExpression>(StringComparer.Ordinal);
        var booleans = new Dictionary<string, bool>(StringComparer.Ordinal);
        var unity = new HashSet<string>(StringComparer.Ordinal);
        var resumed = new Stack<uint>();
        var haste = false;

        for (int pc = 0, steps = 0; pc >= 0 && pc < bytecode.Length && steps < MaxSteps; steps++)
        {
            var statement = bytecode[pc];

            switch (statement)
            {
                case EX_Return or EX_EndOfScript:
                    return locals.TryGetValue(Returned, out var returned)
                        ? new DynamicTextBranch(returned, locals, unity, haste)
                        : null;

                case EX_LetBool { Variable: var variable } let when Name(variable) is { } name:
                    if (Held(let.Assignment, identifier, booleans) is { } outcome) booleans[name] = outcome;
                    else booleans.Remove(name);

                    pc++;
                    break;

                case EX_JumpIfNot jump:
                    pc = Held(jump.BooleanExpression, identifier, booleans) is false
                        ? at.GetValueOrDefault((int)jump.CodeOffset, -1)
                        : pc + 1;
                    break;

                case EX_Jump jump:
                    pc = at.GetValueOrDefault((int)jump.CodeOffset, -1);
                    break;

                case EX_PushExecutionFlow push:
                    resumed.Push(push.PushingAddress);
                    pc++;
                    break;

                case EX_PopExecutionFlowIfNot pop when Held(pop.BooleanExpression, identifier, booleans) is not false:
                    pc++;
                    break;

                case EX_PopExecutionFlowIfNot or EX_PopExecutionFlow:
                    pc = resumed.TryPop(out var address) ? at.GetValueOrDefault((int)address, -1) : -1;
                    break;

                case EX_ComputedJump:
                    return null;

                default:
                    if (FunctionName(statement) == HasteScaler)
                    {
                        haste = true;

                        foreach (var parameter in Parameters(statement))
                        {
                            if (Name(parameter) is { } output &&
                                output.StartsWith(ScalerOutput, StringComparison.Ordinal))
                            {
                                unity.Add(output);
                            }
                        }
                    }

                    if (Assigned(statement) is var (assignee, assignment) && Name(assignee) is { } local)
                    {
                        locals[local] = assignment;
                    }

                    pc++;
                    break;
            }
        }

        return null;
    }

    private static bool? Held(
        KismetExpression? expression, int identifier, IReadOnlyDictionary<string, bool> booleans)
    {
        if (expression is EX_LocalVariable or EX_LocalOutVariable)
        {
            return Name(expression) is { } local && booleans.TryGetValue(local, out var held) ? held : null;
        }

        if (expression is EX_CallMath { StackNode.Name: Negation } negated)
        {
            return Held(negated.Parameters.FirstOrDefault(), identifier, booleans) is { } inner ? !inner : null;
        }

        if (Compared(expression, identifier) is { } outcome) return outcome;

        return FunctionName(expression) is { } invoked && (BareStateWalk.TestsATag(invoked) || invoked == PinnacleTierTest)
            ? false
            : null;
    }

    private static bool? Compared(KismetExpression? expression, int identifier)
    {
        if (expression is not EX_CallMath call) return null;

        var negated = call.StackNode.Name switch
        {
            NotEqual => true,
            Equal => false,
            _ => (bool?)null,
        };

        if (negated is null) return null;
        if (call.Parameters.ElementAtOrDefault(0) is not EX_StructMemberContext member) return null;
        if (Leaf(member.Property) != IdentifierField) return null;
        if (call.Parameters.ElementAtOrDefault(1) is not EX_IntConst compared) return null;

        return (compared.Value == identifier) != negated.Value;
    }

    internal static (KismetExpression Variable, KismetExpression Assignment)? Assigned(
        KismetExpression statement) => statement switch
    {
        EX_LetObj held => (held.Variable, held.Assignment),
        EX_Let let => (let.Variable, let.Assignment),
        _ => null,
    };

    private static KismetExpression[] Parameters(KismetExpression expression) => expression switch
    {
        EX_Context context => Parameters(context.ContextExpression),
        EX_VirtualFunction call => call.Parameters,
        EX_FinalFunction call => call.Parameters,
        _ => [],
    };

    private static KismetExpression[]? Body(UObject cdo) => Body(cdo, Function);

    internal static KismetExpression[]? Body(UObject cdo, string function)
    {
        foreach (var export in cdo.Owner?.GetExports() ?? [])
        {
            if (export is UStruct body && export.Name.Equals(function, StringComparison.Ordinal))
            {
                return body.ScriptBytecode;
            }
        }

        return null;
    }

    internal static string? FunctionName(KismetExpression? expression) => expression switch
    {
        EX_Context context => FunctionName(context.ContextExpression),
        EX_VirtualFunction call => call.VirtualFunctionName.Text,
        EX_FinalFunction call => call.StackNode.Name,
        _ => null,
    };

    internal static string? Name(KismetExpression? expression) => expression switch
    {
        EX_StructMemberContext member => Leaf(member.Property),
        EX_InstanceVariable variable => Leaf(variable.Variable),
        EX_LocalVariable variable => Leaf(variable.Variable),
        EX_LocalOutVariable variable => Leaf(variable.Variable),
        EX_Cast cast => Name(cast.Target),
        _ => null,
    };

    private static string? Leaf(FKismetPropertyPointer pointer) =>
        pointer.New?.Path is { Length: > 0 } path ? path[^1].Text : null;
}
