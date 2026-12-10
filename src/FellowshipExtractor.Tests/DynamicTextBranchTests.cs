using System.Text.Json.Nodes;

using CUE4Parse.UE4.Assets.Exports;
using CUE4Parse.UE4.Assets.Objects;
using CUE4Parse.UE4.Kismet;

using FellowshipExtractor.Extraction;

namespace FellowshipExtractor.Tests;

public sealed class DynamicTextBranchTests
{
    private const string Function = "ResolveDynamicTextFloat";
    private const string HasteScaler = "GetDefaultTimingScalerBasedOnHaste";
    private const string SpiritedVortex = "GA_Meiko_DurationalAoeDamageBuff";
    private const string SpiritedVortexBuff = "GE_Meiko_DurationalAoeDamageBuff_BuffIcon";
    private const string SlowToken = "moveSpeed";
    private const string StarfallVolley = "GA_Bowguy_TargetedAoeDamage";
    private const string TickInterval = "Meiko.DurationalAoeDamageBuff.TickInterval";
    private const string DodgeChance = "Meiko.DurationalAoeDamageBuff.DodgeChanceIncrease";
    private const string MovementSpeed = "Meiko.DurationalAoeDamageBuff.MovementSpeed.Multiplier";
    private const string AbilityTable = "GameplayAbility";
    private const string EffectTable = "GameplayEffect";
    private const string AbilityFloatType = "::AbilityDynamicTextFloat";
    private const string DynamicDescriptionField = "DynamicDescription";
    private const string TokensField = "Tokens";
    private const string TokenNameField = "TokenName";
    private const string TypeField = "Type";
    private const string ObjectField = "Object";
    private const string IdentifierField = "AbilityDynamicTextFloatIdentifier";
    private const string ClassSuffix = "_C";
    private const string DefaultObjectPrefix = "Default__";
    private const int Precision = 9;

    private sealed record Token(string Ability, string Name, int Identifier, string ObjectPath);

    private static readonly Lazy<ConstantsTable> Constants = new(() => new ConstantsTable(Export.Provider));

    private static readonly Lazy<IReadOnlyList<TagRecord>> Tags = new(() =>
        CsvTables.Current([.. CsvTables.ReadTags(Export.Provider)]));

    private static readonly Lazy<AbilityPresentationIndex> Presentation = new(() =>
        new AbilityPresentationIndex(Export.Provider, AssetRegistry.ReadAssets(Export.Provider)));

    private static UObject Default(string objectPath) =>
        Export.Provider.LoadPackage(AbilityPresentationIndex.PackagePath(objectPath)).GetExports()
            .First(export => export.Name.StartsWith(DefaultObjectPrefix, StringComparison.Ordinal));

    private static UObject Ability(string name) => Default(Tokens(name).First().ObjectPath);

    private static KismetExpression[] Body(UObject cdo) => BareStateWalk.Compiled(cdo, Function)!.ScriptBytecode;

    private static string Leaf(string property) => property[(property.LastIndexOf('.') + 1)..];

    private static Func<string, double?> Scalable(UObject cdo)
    {
        var bindings = CurveBindings.Collect(cdo, Constants.Value);

        return property =>
        {
            var values = bindings
                .Where(binding => binding.Value is not null && binding.Values is null)
                .Where(binding => Numbers.Normalize(Leaf(binding.Property)) == Numbers.Normalize(property))
                .Select(binding => binding.Value!.Value)
                .Distinct()
                .ToArray();

            return values.Length == 1 ? values[0] : null;
        };
    }

    private static double Row(string name) =>
        Constants.Value.Lookup(name).Record?.Value ??
        throw new InvalidOperationException($"No constants table has a value for the row {name}.");

    private static int Id(string table, string name) =>
        Tags.Value.Single(tag => tag.Table == table && tag.Name == name).NetId;

    private static IReadOnlyList<Token> Tokens(string ability)
    {
        if (Presentation.Value.Find(ability) is not { } presentation) return [];
        if (PropertyWalk.GetStruct(presentation.Row, DynamicDescriptionField) is not { } dynamic) return [];
        if (PropertyWalk.Get(dynamic, TokensField)?.GenericValue is not UScriptArray tokens) return [];

        var read = new List<Token>();

        foreach (var token in tokens.Properties
                     .Select(entry => entry?.GenericValue)
                     .OfType<FScriptStruct>()
                     .Select(entry => entry.StructType)
                     .OfType<IPropertyHolder>())
        {
            if (PropertyWalk.AsString(PropertyWalk.Get(token, TypeField)?.GenericValue) is not { } type ||
                !type.EndsWith(AbilityFloatType, StringComparison.Ordinal))
            {
                continue;
            }

            if (PropertyWalk.GetString(token, ObjectField) is not { Length: > 0 } objectPath) continue;
            if (AbilityPresentationIndex.AssetName(objectPath) != ability + ClassSuffix) continue;

            read.Add(new Token(
                ability,
                PropertyWalk.GetString(token, TokenNameField)!,
                PropertyWalk.AsOrdinal(PropertyWalk.Get(token, IdentifierField)?.GenericValue) ?? 0,
                objectPath));
        }

        return read;
    }

    private static JsonObject? Placeholder(EntityType type, int id, string token) =>
        Export.Loaded.Documents
            .Single(document => document.Type == type && document.Id == id)
            .Body["placeholders"]?.AsArray()
            .FirstOrDefault(placeholder => placeholder!["key"]!.GetValue<string>().Equals(token, StringComparison.OrdinalIgnoreCase))
            ?.AsObject();

    [Fact]
    public void SpiritedVortexSwitchesOnTheIdentifierAndCallsTheHasteScalerOnce()
    {
        var body = Body(Ability(SpiritedVortex));

        Assert.Contains(body, statement => statement is EX_JumpIfNot);
        Assert.Single(body, statement =>
            statement is EX_Context { ContextExpression: EX_LocalVirtualFunction call } &&
            call.VirtualFunctionName.Text == HasteScaler);
    }

    [Fact]
    public void SpiritedVortexReadsEachIdentifierAlongItsOwnBranch()
    {
        var ability = Ability(SpiritedVortex);
        var body = DynamicTextFloats.Of(ability);
        var scalable = Scalable(ability);

        var period = body.Read(0, scalable)!;
        var dodge = body.Read(1, scalable)!;
        var slow = body.Read(2, scalable)!;

        Assert.True(period.IsNumber);
        Assert.Equal(Row(TickInterval), period.Coefficient, Precision);
        Assert.True(period.ScalesWithHaste);

        Assert.True(dodge.IsNumber);
        Assert.Equal(Row(DodgeChance), dodge.Coefficient, Precision);
        Assert.False(dodge.ScalesWithHaste);

        Assert.True(slow.IsNumber);
        Assert.Equal(1 - Row(MovementSpeed), slow.Coefficient, Precision);
        Assert.False(slow.ScalesWithHaste);
    }

    [Fact]
    public void TheSpiritedVortexDocumentsHaveTheNumberOfEachTokensIdentifier()
    {
        var token = Assert.Single(Tokens(SpiritedVortex));
        var period = Placeholder(EntityType.Ability, Id(AbilityTable, SpiritedVortex), token.Name)!;

        Assert.Equal(0, token.Identifier);
        Assert.Equal(Row(TickInterval), period["value"]!.GetValue<double>(), Precision);
        Assert.True(period["tickrate"]!.GetValue<bool>());

        var slow = Placeholder(EntityType.Effect, Id(EffectTable, SpiritedVortexBuff), SlowToken)!;

        Assert.Equal(1 - Row(MovementSpeed), slow["value"]!.GetValue<double>(), Precision);
        Assert.Null(slow["tickrate"]);
    }

    [Fact]
    public void ABodyWithNoJumpReadsItsOneAssignment()
    {
        var ability = Ability(StarfallVolley);
        var token = Assert.Single(Tokens(StarfallVolley));

        Assert.DoesNotContain(Body(ability), statement => statement is EX_Jump);

        var read = DynamicTextFloats.Of(ability).Read(token.Identifier, Scalable(ability))!;
        var placeholder = Placeholder(EntityType.Ability, Id(AbilityTable, StarfallVolley), token.Name)!;

        Assert.True(read.IsNumber);
        Assert.True(read.ScalesWithHaste);
        Assert.Equal(read.Coefficient, placeholder["value"]!.GetValue<double>(), Precision);
        Assert.True(placeholder["tickrate"]!.GetValue<bool>());
    }

    [Fact]
    public void EveryNumberAnAbilityReturnsForItsOwnTokenIsOnItsDocument()
    {
        var compared = 0;

        foreach (var tag in Tags.Value.Where(tag => tag.Table == AbilityTable))
        {
            foreach (var token in Tokens(tag.Name))
            {
                var ability = Default(token.ObjectPath);

                if (DynamicTextFloats.Of(ability).Read(token.Identifier, Scalable(ability)) is not { IsNumber: true } read)
                {
                    continue;
                }

                if (Placeholder(EntityType.Ability, tag.NetId, token.Name) is not { } placeholder) continue;

                Assert.True(
                    placeholder["value"] is { } value && Math.Abs(value.GetValue<double>() - read.Coefficient) < 1e-9,
                    $"{tag.Name} {token.Name} (identifier {token.Identifier}): the branch returns {read.Coefficient} and " +
                    $"the document has {placeholder["value"]}.");

                Assert.Equal(read.ScalesWithHaste, placeholder["tickrate"]?.GetValue<bool>() ?? false);

                compared++;
            }
        }

        Assert.True(compared > 0);
    }
}
