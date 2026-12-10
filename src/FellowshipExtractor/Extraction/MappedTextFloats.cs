using CUE4Parse.UE4.Assets.Exports;
using CUE4Parse.UE4.Assets.Objects;
using CUE4Parse.UE4.Kismet;

namespace FellowshipExtractor.Extraction;

public static class MappedTextFloats
{
    private const string Function = "ResolveDynamicTextFloat";
    private const string ScalableRead = "GetScalableFloat";
    private const string EntryRead = "Map_Find";
    private const int MaxDepth = 16;

    public static IReadOnlyList<double>? Read(UObject ability, int identifier, ConstantsTable constants)
    {
        if (DynamicTextFloats.Body(ability, Function) is not { Length: > 0 } bytecode) return null;
        if (DynamicTextFloats.Branch(bytecode, identifier) is not { } branch) return null;
        if (Scalable(branch.Returned, branch.Locals, 0) is not { } found) return null;

        var map = bytecode
            .Select(Entry)
            .Where(parameters => DynamicTextFloats.Name(parameters?.ElementAtOrDefault(2)) == found)
            .Select(parameters => DynamicTextFloats.Name(parameters?.FirstOrDefault()))
            .FirstOrDefault();

        if (map is null || PropertyWalk.Get(ability, map)?.GenericValue is not UScriptMap entries) return null;

        var values = new List<double>();

        foreach (var (key, value) in entries.Properties)
        {
            if (PropertyWalk.AsString(key?.GenericValue) is null) continue;
            if (value?.GenericValue is not FScriptStruct { StructType: IPropertyHolder scalable }) return null;
            if (MagnitudeCalculations.Scalable(scalable, constants) is not { } number) return null;

            values.Add(Math.Round(number, 10));
        }

        return values.Count == 0 ? null : values;
    }

    private static string? Scalable(
        KismetExpression? expression, IReadOnlyDictionary<string, KismetExpression> locals, int depth)
    {
        if (depth > MaxDepth) return null;

        return expression switch
        {
            EX_Cast cast => Scalable(cast.Target, locals, depth + 1),
            EX_CallMath call when call.StackNode.Name.StartsWith(ScalableRead, StringComparison.Ordinal) =>
                DynamicTextFloats.Name(call.Parameters.FirstOrDefault()),
            _ when DynamicTextFloats.Name(expression) is { } name && locals.TryGetValue(name, out var bound) =>
                Scalable(bound, locals, depth + 1),
            _ => null,
        };
    }

    private static KismetExpression[]? Entry(KismetExpression statement)
    {
        var context = statement switch
        {
            EX_Context direct => direct,
            EX_Let { Assignment: EX_Context assigned } => assigned,
            EX_LetBool { Assignment: EX_Context assigned } => assigned,
            _ => null,
        };

        return context?.ContextExpression is EX_FinalFunction { StackNode.Name: EntryRead } call ? call.Parameters : null;
    }
}
