using CUE4Parse.UE4.Assets.Exports;
using CUE4Parse.UE4.Assets.Objects;
using CUE4Parse.UE4.Kismet;
using CUE4Parse.UE4.Objects.Engine.Curves;
using CUE4Parse.UE4.Objects.UObject;

using Fellowship.SDK.Models;

namespace FellowshipExtractor.Extraction;

/// <summary>
/// The <c>CurveFloat</c> assets an ability's graph evaluates: each <c>&lt;variable&gt;.GetFloatValue(time)</c> call whose
/// variable is an instance variable of the class default object naming a <c>CurveFloat</c>. Calamity Rift
/// (<c>GA_FK_BossFreezingWaterlord_ExplodePuddles</c>) reads <c>DamageCurve</c> this way in
/// <c>CalculateTotalDamageMultiplierForTarget</c> at offsets 465 and 870.
/// </summary>
public static class EvaluatedCurves
{
    private const string Evaluate = "GetFloatValue";
    private const string CurveClass = "CurveFloat";
    private const string CurveField = "FloatCurve";
    private const string KeysField = "Keys";
    private const string EnumScope = "::";

    public static IReadOnlyList<EvaluatedCurve> Of(UObject? cdo)
    {
        if (cdo is null) return [];

        var properties = new SortedSet<string>(StringComparer.Ordinal);

        foreach (var export in cdo.Owner?.GetExports() ?? [])
        {
            if (export is not UStruct { ScriptBytecode: { Length: > 0 } bytecode }) continue;

            foreach (var statement in bytecode)
            {
                foreach (var expression in BytecodeGates.Descendants(statement, 0))
                {
                    if (expression is EX_Context context &&
                        RowSinks.Calling(context.ContextExpression) == Evaluate &&
                        context.ObjectExpression is EX_InstanceVariable &&
                        DynamicTextFloats.Name(context.ObjectExpression) is { } variable)
                    {
                        properties.Add(variable);
                    }
                }
            }
        }

        var curves = new List<EvaluatedCurve>();

        foreach (var property in properties)
        {
            if (PropertyWalk.Get(cdo, property)?.GenericValue is not FPackageIndex { IsNull: false } index) continue;

            if (index.Load<UObject>() is not { } asset || asset.ExportType != CurveClass) continue;

            curves.Add(new EvaluatedCurve(property, asset.Name, Read(asset)));
        }

        return curves;
    }

    private static Curve Read(UObject asset)
    {
        if (PropertyWalk.Get(asset, CurveField)?.GenericValue is not FScriptStruct { StructType: { } curve })
        {
            throw new InvalidOperationException($"{asset.GetPathName()} has no {CurveField}.");
        }

        var (points, modes) = curve switch
        {
            FRichCurve rich => (
                rich.Keys.Select(key => new CurvePoint(Widened(key.Time), Widened(key.Value))).ToList(),
                rich.Keys.Select(key => key.InterpMode.ToString()).ToHashSet(StringComparer.Ordinal)),
            FStructFallback fallback => (
                CurveRows.Keys(fallback).Select(key => new CurvePoint(key.Time, key.Value)).ToList(),
                FallbackModes(fallback).ToHashSet(StringComparer.Ordinal)),
            _ => throw new InvalidOperationException(
                $"{asset.GetPathName()} has a {CurveField} of {curve.GetType().Name}, which no reader here takes."),
        };

        if (points.Count == 0) throw new InvalidOperationException($"{asset.GetPathName()} reads no keys.");

        if (modes.Count != 1)
        {
            throw new InvalidOperationException(
                $"{asset.GetPathName()} interpolates {(modes.Count == 0 ? "by no stated mode" : string.Join(" and ", modes))}, " +
                "so no one rule reads a value between its keys.");
        }

        points.Sort((left, right) => left.Time.CompareTo(right.Time));

        return new Curve(Member(modes.Single())!, points);
    }

    private static IEnumerable<string> FallbackModes(FStructFallback curve)
    {
        if (PropertyWalk.Get(curve, KeysField)?.GenericValue is not UScriptArray keys) yield break;

        foreach (var key in keys.Properties)
        {
            switch (key?.GenericValue)
            {
                case FScriptStruct { StructType: FRichCurveKey rich }:
                    yield return rich.InterpMode.ToString();
                    break;
                case FScriptStruct { StructType: IPropertyHolder holder }
                    when PropertyWalk.AsString(PropertyWalk.Get(holder, "InterpMode")?.GenericValue) is { } mode:
                    yield return mode;
                    break;
            }
        }
    }

    private static string? Member(string? value) =>
        value is null ? null : value.IndexOf(EnumScope, StringComparison.Ordinal) is var scope and >= 0
            ? value[(scope + EnumScope.Length)..]
            : value;

    private static double Widened(float value) => PropertyWalk.AsNumber(value)!.Value;
}
