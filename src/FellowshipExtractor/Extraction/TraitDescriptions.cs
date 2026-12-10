using System.Globalization;
using CUE4Parse.UE4.Assets.Exports;
using CUE4Parse.UE4.Assets.Objects;

namespace FellowshipExtractor.Extraction;

public sealed record TraitDescription(string Text)
{
    public string? Template { get; init; }

    public IReadOnlyDictionary<string, Placeholder>? Placeholders { get; init; }

    public IReadOnlyList<RankRun>? Runs { get; init; }
}

public static class TraitDescriptions
{
    public const string Field = "DynamicDescription";
    public const string AllLevelsField = "ShowAllLevels";
    public const string RankSeparator = " / ";

    private const string TextField = "Text";
    private const string TokensField = "Tokens";
    private const string TokenNameField = "TokenName";
    private const string TypeField = "Type";
    private const string MagnitudeType = "Magnitude";
    private const string MagnitudeField = "Magnitude";
    private const string CalculationTypeField = "MagnitudeCalculationType";
    private const string ScalableFloatCalculation = "ScalableFloat";
    private const string ScalableFloatField = "ScalableFloatMagnitude";
    private const string ValueField = "Value";
    private const string CurveField = "Curve";
    private const string RowNameField = "RowName";
    private const string PercentField = "ShowPercent";
    private const string InvertField = "InvertValue";
    private const string OpField = "ModifierOp";
    private const string EnumScope = "::";
    private const string PercentSign = "%";

    private const string Raw = "raw";
    private const string Delta = "delta";
    private const string Plain = "plain";
    private const string Ticks = "ticks";

    public static TraitDescription? Of(string trait, IPropertyHolder row, int? maxRank, ConstantsTable constants)
    {
        if (PropertyWalk.GetStruct(row, Field) is not { } dynamic) return null;
        if (PropertyWalk.GetText(dynamic, TextField) is not { } text) return null;

        var template = text;
        var ranks = maxRank ?? 1;
        var placeholders = new Dictionary<string, Placeholder>(StringComparer.Ordinal);
        var runs = new List<RankRun>();

        if (PropertyWalk.Get(dynamic, TokensField)?.GenericValue is UScriptArray tokens)
        {
            foreach (var entry in tokens.Properties)
            {
                if (entry?.GenericValue is not FScriptStruct { StructType: IPropertyHolder token }) continue;
                if (PropertyWalk.GetString(token, TokenNameField) is not { } declared) continue;

                var written = DescriptionTokens.Tokens(text)
                    .FirstOrDefault(name => name.Equals(declared, StringComparison.OrdinalIgnoreCase));

                if (written is null) continue;

                var read = Read(trait, declared, token, constants);

                if (read.AllLevels && ranks > 1)
                {
                    var run = Run(trait, declared, read, ranks);

                    text = text.Replace($"{{{written}}}", run.Literal, StringComparison.Ordinal);
                    runs.Add(run);
                }
                else
                {
                    placeholders[written] = Single(trait, declared, read, ranks);
                }
            }
        }

        return new TraitDescription(text)
        {
            Template = template,
            Placeholders = placeholders.Count == 0 ? null : placeholders,
            Runs = runs.Count == 0 ? null : runs,
        };
    }

    private static Token Read(string trait, string name, IPropertyHolder token, ConstantsTable constants)
    {
        var type = PropertyWalk.GetString(token, TypeField);

        if (type?.EndsWith(EnumScope + MagnitudeType, StringComparison.Ordinal) is not true)
        {
            throw new InvalidOperationException(
                $"{trait}'s description token {name} is of type {type}, and a trait description token is read as a " +
                $"{MagnitudeType} alone.");
        }

        var magnitude = PropertyWalk.GetStruct(token, MagnitudeField);
        var calculation = magnitude is null ? null : PropertyWalk.GetString(magnitude, CalculationTypeField);
        var scalable = magnitude is null ? null : PropertyWalk.GetStruct(magnitude, ScalableFloatField);

        if (scalable is null ||
            calculation?.EndsWith(EnumScope + ScalableFloatCalculation, StringComparison.Ordinal) is not true ||
            PropertyWalk.AsNumber(PropertyWalk.Get(scalable, ValueField)?.GenericValue) is not { } multiplier)
        {
            throw new InvalidOperationException(
                $"{trait}'s description token {name} has the magnitude calculation {calculation}, and a trait " +
                $"description token is read from its {ScalableFloatField} alone.");
        }

        var rowName = PropertyWalk.GetStruct(scalable, CurveField) is { } curve
            ? PropertyWalk.GetString(curve, RowNameField)
            : null;

        ConstantRecord? record = null;

        if (rowName is not null)
        {
            record = constants.Lookup(rowName).Record
                ?? throw new InvalidOperationException(
                    $"{trait}'s description token {name} reads {rowName}, and no constants table has that row.");
        }

        var read = new Token(
            multiplier,
            record,
            Flag(token, PercentField),
            Flag(token, InvertField),
            Flag(token, AllLevelsField),
            GameplayEffects.Multiplies(PropertyWalk.AsOrdinal(PropertyWalk.Get(token, OpField)?.GenericValue)));

        if ((read.Multiplies && !read.Percent) || (read.Inverted && !read.Multiplies))
        {
            throw new InvalidOperationException(
                $"{trait}'s description token {name} has {PercentField} {read.Percent}, {InvertField} {read.Inverted} " +
                $"and a multiplying {OpField} {read.Multiplies}. No trait description has printed that combination, " +
                "so no text states the number the game prints for it.");
        }

        return read;
    }

    private static RankRun Run(string trait, string name, Token token, int ranks)
    {
        if (token.Record is not { } record)
        {
            throw new InvalidOperationException(
                $"{trait}'s description token {name} has {AllLevelsField} set and binds no constants row.");
        }

        var transform = Transform(trait, name, token);
        var ticks = transform == Ticks ? (int)token.Multiplier : (int?)null;
        var values = Enumerable.Range(1, ranks).Select(rank => At(trait, name, record, rank)).ToArray();

        string[] printed =
        [
            .. values.Select(value =>
                DynamicTextRows.Printed(RankRuns.Apply(transform, value, ticks ?? 1)) +
                (token.Percent ? PercentSign : string.Empty)),
        ];

        return new RankRun(string.Join(RankSeparator, printed), printed)
        {
            Values = [.. values.Select(value => (double?)value)],
            Key = record.Key,
            Transform = transform,
            Ticks = ticks,
        };
    }

    private static Placeholder Single(string trait, string name, Token token, int ranks)
    {
        double[] values = token.Record is { } record
            ? [.. Enumerable.Range(1, ranks).Select(rank => At(trait, name, record, rank)).Distinct()]
            : [1];

        if (values is not [var value])
        {
            throw new InvalidOperationException(
                $"{trait}'s description token {name} has no {AllLevelsField}, and {token.Record?.Key} differs by rank: " +
                $"{string.Join(RankSeparator, values.Select(DynamicTextRows.Printed))}.");
        }

        return new Placeholder
        {
            Value = token.Multiplier * value,
            Percent = token.Percent ? true : null,
            Multiplies = token.Multiplies ? true : null,
            Format = token.Inverted ? Reductions.Format : null,
            Constants = token.Record is { } bound
                ? new Dictionary<string, object?>(StringComparer.Ordinal)
                {
                    [bound.Key] = bound.Values.Length > 1 ? bound.Values : bound.Value,
                }
                : null,
        };
    }

    private static string Transform(string trait, string name, Token token) => token switch
    {
        { Percent: true, Multiplies: false, Multiplier: 1 } => Raw,
        { Percent: true, Multiplies: false, Multiplier: >= 2 } when token.Multiplier == Math.Truncate(token.Multiplier) => Ticks,
        { Percent: true, Multiplies: true, Inverted: false, Multiplier: 1 } => Delta,
        { Percent: true, Multiplies: true, Inverted: true, Multiplier: 1 } => Reductions.Format,
        { Percent: false, Multiplier: 1 } => Plain,
        _ => throw new InvalidOperationException(
            $"{trait}'s description token {name} multiplies {token.Record?.Key} by " +
            $"{token.Multiplier.ToString(CultureInfo.InvariantCulture)} with {PercentField} {token.Percent} and a " +
            $"multiplying {OpField} {token.Multiplies}, and no rank run transform states that product."),
    };

    private static double At(string trait, string name, ConstantRecord record, int rank)
    {
        var at = record.Values.Length == 1 ? 0 : rank - 1;

        if (at < record.Values.Length && record.Values[at] is { } value &&
            (record.Values.Length == 1 || record.Columns[at] == rank.ToString(CultureInfo.InvariantCulture)))
        {
            return value;
        }

        throw new InvalidOperationException(
            $"{trait}'s description token {name} reads {record.Key}, and the row has no value at rank {rank}.");
    }

    private static bool Flag(IPropertyHolder token, string name) =>
        PropertyWalk.Get(token, name)?.GenericValue is true;

    private readonly record struct Token(
        double Multiplier, ConstantRecord? Record, bool Percent, bool Inverted, bool AllLevels, bool Multiplies);
}
