using System.Text.Json.Nodes;

using CUE4Parse.UE4.Assets.Exports;
using CUE4Parse.UE4.Assets.Objects;

using FellowshipExtractor.Extraction;

namespace FellowshipExtractor.Tests;

public sealed class TalentDescriptionTests
{
    private const string TalentDataClass = "CRTalentData";
    private const string MeikosTree = "DA_Talents_Meiko";
    private const string ResonanceOfEarth = "CAA_Talent_Meiko_Talent2";
    private const string ResonanceOfEarthBuff = "GE_Meiko_Talent_DamageSoakBuff_IncreasedIncomingHealing_Buff";
    private const string EffectTable = "GameplayEffect";
    private const string AbilityTable = "GameplayAbility";
    private const string ForbiddenTechnique = "CAA_Talent_Meiko_Talent9";
    private const string ForbiddenTechniqueDebuff = "GE_Meiko_Talent_MeleeDamageImmediateSelfBuff_DamageBuilder_Debuff";
    private const string ForbiddenTechniqueRows = "Meiko.MeleeDamageImmediateSelfBuff.Talent.DamageBuilder.";
    private const string DoublePalmStrike = "GA_Meiko_MeleeDamageImmediateSelfBuff";
    private const string TalentsField = "Talents";
    private const string AugmentationField = "CharacterAugmentationAsset";
    private const string StaticDescriptionField = "DetailedDescription";

    private static readonly Lazy<IReadOnlyList<TagRecord>> Tags = new(() =>
        CsvTables.Current([.. CsvTables.ReadTags(Export.Provider)]));

    private static readonly Lazy<TalentDescriptions> Descriptions = new(() => new TalentDescriptions(
        Export.Provider,
        new ConstantsTable(Export.Provider),
        new EffectCalculationPresets(Export.Provider, AssetRegistry.ReadAssets(Export.Provider)),
        Export.Provider.MappingsContainer!.MappingsForGame!,
        new HashSet<string>(StringComparer.OrdinalIgnoreCase),
        NameOf));

    private static readonly Lazy<AbilityPresentationIndex> Presentation = new(() =>
        new AbilityPresentationIndex(Export.Provider, AssetRegistry.ReadAssets(Export.Provider)));

    private static string? NameOf(string name, UObject asset) =>
        Display.From((IPropertyHolder?)Presentation.Value.Find(name)?.Row ?? EffectUiData.Find(asset), asset).Name;

    private static IPropertyHolder[] Talents()
    {
        var tree = AssetRegistry.ReadAssets(Export.Provider)
            .Single(asset => asset.AssetClass.Text == TalentDataClass && asset.AssetName.Text == MeikosTree);

        var data = Export.Provider.LoadPackage(AbilityPresentationIndex.PackagePath(tree.ObjectPath)).GetExports()
            .Single(export => export.Name == MeikosTree);

        return
        [
            .. Assert.IsType<UScriptArray>(PropertyWalk.Get(data, TalentsField)?.GenericValue).Properties
                .Select(talent => talent?.GenericValue)
                .OfType<FScriptStruct>()
                .Select(talent => talent.StructType)
                .OfType<IPropertyHolder>(),
        ];
    }

    private static string? Augmentation(IPropertyHolder talent) =>
        PropertyWalk.GetString(talent, AugmentationField) is { } path ? AbilityPresentationIndex.AssetName(path) : null;

    private static int Id(string table, string name) =>
        Tags.Value.Single(tag => tag.Table == table && tag.Name == name).NetId;

    private static JsonObject Document(EntityType type, int id) =>
        Export.Loaded.Documents.Single(document => document.Type == type && document.Id == id).Body;

    [Fact]
    public void ResonanceOfEarthHasItsTextInItsDynamicDetailedDescription()
    {
        var talent = Talents().Single(entry => Augmentation(entry) == ResonanceOfEarth);

        Assert.Null(PropertyWalk.GetText(talent, StaticDescriptionField));

        var read = Descriptions.Value.Of(ResonanceOfEarth, talent)!;

        Assert.Contains("{reducedDamage} reduced damage", read.Text);
        Assert.Contains("for {duration}.", read.Text);

        var reduced = read.Placeholders["reducedDamage"];

        Assert.Equal(0.8, reduced.Value);
        Assert.True(reduced.Percent);
        Assert.True(reduced.Multiplies);
        Assert.Equal(Reductions.Format, reduced.Format);

        var duration = read.Placeholders["duration"];

        Assert.Equal(8, duration.Value);
        Assert.Equal(DescriptionTokens.Seconds, duration.Unit);
    }

    [Fact]
    public void TheResonanceOfEarthDocumentHasItsDescriptionAndChangesItsBuffsDuration()
    {
        var talent = Talents().Single(entry => Augmentation(entry) == ResonanceOfEarth);
        var read = Descriptions.Value.Of(ResonanceOfEarth, talent)!;
        var id = Id(TalentTrees.AugmentationTable, ResonanceOfEarth);
        var buff = Id(EffectTable, ResonanceOfEarthBuff);
        var document = Document(EntityType.Talent, id);

        Assert.Equal(read.Text, document["description"]!.GetValue<string>());
        Assert.Equal(
            read.Placeholders.Keys.Order(StringComparer.Ordinal),
            document["placeholders"]!.AsArray().Select(placeholder => placeholder!["key"]!.GetValue<string>()).Order(StringComparer.Ordinal));

        var change = Assert.Single(document["changes"]!.AsArray())!;

        Assert.Equal("effect", change["target"]!["type"]!.GetValue<string>());
        Assert.Equal(buff, change["target"]!["id"]!.GetValue<int>());
        Assert.Equal("duration", change["field"]!.GetValue<string>());
        Assert.Equal(8, change["value"]!.GetValue<double>());

        var changedBy = Assert.Single(Document(EntityType.Effect, buff)["changedBy"]!.AsArray())!;

        Assert.Equal("talent", changedBy["type"]!.GetValue<string>());
        Assert.Equal(id, changedBy["id"]!.GetValue<int>());
    }

    [Fact]
    public void ATalentWithADetailedDescriptionHasThatTextOnItsDocument()
    {
        var talents = Export.Loaded.Documents
            .Where(document => document.Type == EntityType.Talent)
            .ToDictionary(document => document.Id, document => document.Body);

        var written = Talents()
            .Where(entry => PropertyWalk.Get(entry, TalentTrees.DisabledInGameField)?.GenericValue is not true)
            .Where(entry => Augmentation(entry) is not null && PropertyWalk.GetText(entry, StaticDescriptionField) is not null)
            .Where(entry => talents.ContainsKey(Id(TalentTrees.AugmentationTable, Augmentation(entry)!)))
            .ToArray();

        Assert.NotEmpty(written);

        foreach (var talent in written)
        {
            Assert.Null(Descriptions.Value.Of(Augmentation(talent)!, talent));

            var document = talents[Id(TalentTrees.AugmentationTable, Augmentation(talent)!)];

            Assert.Equal(PropertyWalk.GetText(talent, StaticDescriptionField), document["description"]!.GetValue<string>());
        }
    }

    [Fact]
    public void ForbiddenTechniqueNamesItsAbilitiesAndReadsItsMagnitudesFromTheirRows()
    {
        var talent = Talents().Single(entry => Augmentation(entry) == ForbiddenTechnique);
        var read = Descriptions.Value.Of(ForbiddenTechnique, talent)!;
        var constants = new ConstantsTable(Export.Provider);

        Assert.Equal(
            Document(EntityType.Ability, Id(AbilityTable, DoublePalmStrike))["name"]!.GetValue<string>(),
            read.Placeholders["ability"].Text);
        Assert.Equal(
            Document(EntityType.Effect, Id(EffectTable, ForbiddenTechniqueDebuff))["name"]!.GetValue<string>(),
            read.Placeholders["debuff"].Text);

        foreach (var (token, leaf, percent) in new (string, string, bool?)[]
        {
            ("accDamage", "DamageDealtMultiplier", true),
            ("damagePeriod", "Period", null),
            ("maxStacks", "MaxStackCount", null),
            ("DR", "DamageReductionPerStack", true),
        })
        {
            var row = ForbiddenTechniqueRows + leaf;
            var placeholder = read.Placeholders[token];

            Assert.Equal(constants.Lookup(row).Record!.Value.Value, placeholder.Value);
            Assert.Equal(percent, placeholder.Percent);
            Assert.Equal(row, Assert.Single(placeholder.Constants!).Key);
        }

        Assert.Equal(DescriptionTokens.Seconds, read.Placeholders["debuffDuration"].Unit);
        Assert.Equal(
            read.Text,
            Document(EntityType.Talent, Id(TalentTrees.AugmentationTable, ForbiddenTechnique))["description"]!.GetValue<string>());
    }
}
