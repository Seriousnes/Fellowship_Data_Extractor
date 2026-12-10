using CUE4Parse.UE4.Assets.Exports;
using CUE4Parse.UE4.Assets.Exports.Engine;
using CUE4Parse.UE4.Assets.Objects;

using FellowshipExtractor.Extraction;

namespace FellowshipExtractor.Tests;

public sealed class PinnacleTierTests
{
    private const string Arbiter = "fellowship/Content/Characters/NPC/SandTomb/BossArbiter/AI/AIBC_ST_BossArbiter";
    private const string DefenseEye = "fellowship/Content/Characters/NPC/SandTomb/BossDefenseEye/AI/AIBC_ST_BossDefenseEye";
    private const string AbilityClassField = "AbilityClass";
    private const string AbilityUnlockLevel = "AbilityUnlock.Level";

    private static UCurveTable Modifiers() =>
        CurveRows.Load(Export.Provider, DungeonScoring.ModifierTable, "the damage and scale of the dungeon modifiers");

    private static (string Ability, string? Tier)[] Slots(string package)
    {
        var mappings = Export.Provider.MappingsContainer!.MappingsForGame!;

        return Export.Provider.LoadPackage(package).GetExports()
            .SelectMany(export => PropertyWalk.Walk(export))
            .Select(walked => walked.Value)
            .OfType<FScriptStruct>()
            .Select(entry => entry.StructType)
            .OfType<IPropertyHolder>()
            .Where(slot => PropertyWalk.GetString(slot, AbilityClassField) is not null)
            .Select(slot => (Named(PropertyWalk.GetString(slot, AbilityClassField)!), PhaseCooldowns.PinnacleTier(slot, mappings)))
            .ToArray();
    }

    private static string Named(string path) => path[(path.LastIndexOf('/') + 1)..].Split('.')[0];

    [Fact]
    public void TheDungeonModifiersAreTheDamageAndScaleRowsAndEveryAbilityUnlockRowOfTheTable()
    {
        var table = Modifiers();
        var unlocks = table.RowMap.Keys
            .Select(key => key.Text)
            .Where(name => name.StartsWith(EnemySettings.AbilityUnlockRows, StringComparison.Ordinal))
            .ToArray();

        Assert.Contains(AbilityUnlockLevel, unlocks);
        Assert.Equal(
            EnemySettings.DungeonModifierRows.Concat(unlocks).Order(StringComparer.Ordinal),
            EnemySettings.DungeonModifiersOf(table).Keys.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void TheSettingsHaveEachDungeonModifierRowWithTheValueTheTableHolds()
    {
        var read = EnemySettings.DungeonModifiersOf(Modifiers());
        var settings = Export.Loaded.Settings;

        Assert.Equal(
            read.Keys.Order(StringComparer.Ordinal),
            settings.DungeonModifiers.Keys.Order(StringComparer.Ordinal));
        Assert.All(read, row => Assert.Equal(row.Value, settings.DungeonModifiers[row.Key]));
        Assert.Equal<double?>(settings.ModifierAbilityUnlock, settings.DungeonModifiers[AbilityUnlockLevel]);
    }

    [Fact]
    public void TheArbitersSpawnOrbsSlotsRequireThePinnacleTierNightmare()
    {
        Assert.Equal(
            [("GA_ST_BossArbiter_SpawnOrbs", "Nightmare"), ("GA_ST_BossArbiter_SpawnOrbs", "Nightmare")],
            Slots(Arbiter).Where(slot => slot.Tier is not null));
    }

    [Fact]
    public void TheDefenseEyesDelayedAoePlacementSlotRequiresThePinnacleTierHard()
    {
        Assert.Equal(
            [("GA_ST_BossDefenseEye_ApplyDelayedAoePlacementDebuffToAll", "Hard")],
            Slots(DefenseEye).Where(slot => slot.Tier is not null));
    }
}
