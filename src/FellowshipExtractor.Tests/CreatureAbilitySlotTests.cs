using System.Text.Json;
using System.Text.Json.Nodes;

using Fellowship.SDK.Documents;
using Fellowship.SDK.Models;
using FellowshipExtractor.Extraction;

namespace FellowshipExtractor.Tests;

/// <summary>
/// A creature's ability slots, each ability's targeting and the settings an enemy's actions read, against two creatures
/// of the Pirate Raid: Barbarous Lasher (<c>AIBC_PR_BarbarousLasher</c>) and First Mate Marrow (<c>AIBC_PR_BossAnchor</c>).
/// </summary>
public sealed class CreatureAbilitySlotTests
{
    private static T Document<T>(EntityType type, int id) where T : EntityDocument =>
        Export.Loaded.Documents.Single(row => row.Type == type && row.Id == id).Body.Deserialize<T>(EntityDocuments.Options)!;

    private static CreatureAbility Slot(int creature, int ability) =>
        Document<CreatureDocument>(EntityType.Creature, creature).Abilities!.Single(slot => slot.Ability.Id == ability);

    [Fact]
    public void BarbarousLashersAttackHasAThreeSecondCooldownAtPriorityZeroOnTheThreatTarget()
    {
        var slot = Slot(128, 610);

        Assert.Equal("TimerBased", slot.Activation);
        Assert.Equal(0, slot.Priority);
        Assert.Equal(new PhaseCooldown("FixedValue") { Seconds = 3 }, slot.Cooldown);
        Assert.Null(slot.DifficultyUnlocked);

        var attack = Document<AbilityDocument>(EntityType.Ability, 610);

        Assert.Equal("AIThreat", attack.TargetAcquisition);
        Assert.Equal("Threat", attack.TargetSelection!.Type);
        Assert.Equal("ThreatSorted", attack.TargetSelection.ThreatMode);
        Assert.True(attack.AutoAttack);
    }

    [Fact]
    public void BarbarousLashersCrushArmorUnlocksAtDifficulty7WithAnUninterruptibleCast()
    {
        var slot = Slot(128, 609);

        Assert.Equal(new PhaseCooldown("RandomRange") { MinSeconds = 9, MaxSeconds = 22 }, slot.InitialCooldown);
        Assert.Equal(new PhaseCooldown("FixedValue") { Seconds = 18 }, slot.Cooldown);
        Assert.Equal(new PhaseCooldown("FixedValue") { Seconds = 1.5 }, slot.PostAbilityPadding);
        Assert.Equal(2, slot.Priority);
        Assert.Equal(7, slot.DifficultyUnlocked);

        Assert.False(Document<AbilityDocument>(EntityType.Ability, 609).CastInterruptible);
    }

    [Fact]
    public void FirstMateMarrowsSlotsHaveTheirTimersAndPriorities()
    {
        var strike = Slot(125, 592);

        Assert.Equal(new PhaseCooldown("FixedValue") { Seconds = 3.5 }, strike.Cooldown);
        Assert.Equal(0, strike.Priority);
        Assert.Equal("Threat", Document<AbilityDocument>(EntityType.Ability, 592).TargetSelection!.Type);

        var wavestomp = Slot(125, 599);

        Assert.Equal(7, wavestomp.InitialCooldown!.Seconds);
        Assert.Equal(17, wavestomp.Cooldown!.Seconds);
        Assert.Equal(3, wavestomp.Priority);
        Assert.Equal("RandomActorSet", Document<AbilityDocument>(EntityType.Ability, 599).TargetSelection!.Type);

        var keelhaul = Slot(125, 1763);

        Assert.Equal(new PhaseCooldown("RandomRange") { MinSeconds = 15, MaxSeconds = 15 }, keelhaul.InitialCooldown);
        Assert.Equal(new PhaseCooldown("RandomRange") { MinSeconds = 40, MaxSeconds = 40 }, keelhaul.Cooldown);
        Assert.Equal(9, keelhaul.Priority);
        Assert.Equal(7, keelhaul.DifficultyUnlocked);

        var highTide = Slot(125, 1786);

        Assert.Equal(40, highTide.InitialCooldown!.Seconds);
        Assert.Equal(70, highTide.Cooldown!.Seconds);
        Assert.Equal(10, highTide.Priority);
    }

    [Fact]
    public void FirstMateMarrowHasItsPhasesByTag()
    {
        var phases = Document<CreatureDocument>(EntityType.Creature, 125).Phases!;

        Assert.Contains(phases, phase => phase.Tag == "AIPhase.DefaultCombat" && phase.Type == "Unique");
        Assert.Contains(phases, phase => phase.Tag == "AIPhase.Custom.PR.BossAnchor.HighTide");
    }

    /// <summary>
    /// <c>BP_NPC_Critter_PolymorphChickenLarge</c> and <c>BP_NPC_Critter_PolymorphChickenSmall</c> have no
    /// <c>BehaviorComponentClass</c>, <c>CharacterTags</c>, <c>Abilities</c> or <c>PassiveGameplayEffects</c>. Their parent
    /// <c>BP_NPC_Critter_PolymorphChickenMedium</c> has the first two, and <c>BP_AICharacter</c> the last two.
    /// </summary>
    [Theory]
    [InlineData(276)]
    [InlineData(277)]
    [InlineData(278)]
    public void APolymorphChickenHasTheSlotsPhasesRankAndPassivesOfItsBlueprintChain(int creature)
    {
        var peck = Slot(creature, 1479);

        Assert.Equal("Default Combat", peck.Phase);
        Assert.Equal("TimerBased", peck.Activation);
        Assert.Equal(0, peck.Priority);
        Assert.True(peck.Interruptible);
        Assert.False(peck.Shown);
        Assert.Equal(new PhaseCooldown("FixedValue") { Seconds = 2.1 }, peck.Cooldown);
        Assert.Null(peck.InitialCooldown);

        Assert.Equal("Spawn", Slot(creature, 1540).Phase);

        var chicken = Document<CreatureDocument>(EntityType.Creature, creature);

        Assert.Equal(CreatureRank.Elite, chicken.Rank);
        Assert.Equal(
            ["AIPhase.Idle", "AIPhase.DefaultCombat", "AIPhase.Spawn"],
            chicken.Phases!.Select(phase => phase.Tag));
        Assert.Equal(
            [(EntityType.Ability, 6), (EntityType.Effect, 155)],
            chicken.Passives!.Select(passive => (passive.Ability.Type, passive.Ability.Id)));

        var attack = Document<AbilityDocument>(EntityType.Ability, 1479);

        Assert.Equal("AIThreat", attack.TargetAcquisition);
        Assert.Equal("Threat", attack.TargetSelection!.Type);
        Assert.Equal("ThreatSorted", attack.TargetSelection.ThreatMode);
        Assert.True(attack.AutoAttack);
        Assert.Equal(
            [276, 277, 278],
            attack.Origins!.Where(origin => origin.Type == EntityType.Creature).Select(origin => origin.Id));
    }

    /// <summary>
    /// <c>GE_NPCAttributesBase</c> is in <c>BP_AICharacter</c>'s <c>PassiveGameplayEffects</c>, and in the same field of
    /// every creature class with its own.
    /// </summary>
    [Fact]
    public void EveryCreatureHasTheBaseAttributesEffectOfBpAiCharacter()
    {
        var creatures = Export.Loaded.Documents.Where(row => row.Type == EntityType.Creature).ToArray();

        Assert.All(creatures, row => Assert.Contains(
            row.Body["passives"]!.AsArray(),
            passive => passive!["ability"]!["type"]!.GetValue<string>() == "effect" &&
                       passive["ability"]!["id"]!.GetValue<int>() == 155));
    }

    [Fact]
    public void EverySlotOfADungeonCreatureHasAnActivationAndAPriority()
    {
        var slots = Export.Loaded.Documents
            .Where(row => row.Type == EntityType.Creature && row.Body["foundIn"] is JsonArray { Count: > 0 })
            .SelectMany(row => row.Body["abilities"]?.AsArray() ?? [])
            .Where(slot => slot!["ability"]!["type"]!.GetValue<string>() == "ability")
            .ToArray();

        Assert.Equal(737, slots.Length);
        Assert.All(slots, slot => Assert.NotNull(slot!["activation"]));
        Assert.All(slots, slot => Assert.NotNull(slot!["priority"]));
    }

    [Fact]
    public void OfTheDungeonCreaturesAbilities189HaveNoTargetPolicy()
    {
        var slotted = Export.Loaded.Documents
            .Where(row => row.Type == EntityType.Creature && row.Body["foundIn"] is JsonArray { Count: > 0 })
            .SelectMany(row => row.Body["abilities"]?.AsArray() ?? [])
            .Where(slot => slot!["ability"]!["type"]!.GetValue<string>() == "ability")
            .Select(slot => slot!["ability"]!["id"]!.GetValue<int>())
            .ToHashSet();

        var abilities = Export.Loaded.Documents
            .Where(row => row.Type == EntityType.Ability && slotted.Contains(row.Id))
            .ToArray();

        Assert.Equal(681, abilities.Length);
        Assert.Equal(3, abilities.Count(row => row.Body["targetSelection"]?["preferredRole"] is not null));
        Assert.Equal(6, abilities.Count(row => row.Body["targetSelection"]?["healthOrder"] is not null));
        Assert.Equal(189, abilities.Count(row => row.Body["targetAcquisition"] is null));
        Assert.Equal(307, abilities.Count(row =>
            row.Body["targetAcquisition"]?.GetValue<string>() == "AIThreat" &&
            row.Body["targetSelection"]?["type"]?.GetValue<string>() == "Threat"));
    }

    [Fact]
    public void NoDungeonCreatureAbilityTakesItsTargetPolicyFromAParentBlueprint()
    {
        var slotted = Export.Loaded.Documents
            .Where(row => row.Type == EntityType.Creature && row.Body["foundIn"] is JsonArray { Count: > 0 })
            .SelectMany(row => row.Body["abilities"]?.AsArray() ?? [])
            .Where(slot => slot!["ability"]!["type"]!.GetValue<string>() == "ability")
            .Select(slot => slot!["ability"]!["id"]!.GetValue<int>())
            .ToHashSet();

        var provider = Export.Provider;
        var assets = AssetRegistry.ReadAssets(provider)
            .GroupBy(asset => asset.AssetName.Text, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.OrdinalIgnoreCase);
        var reads = new CreatureAbilityReads(provider, provider.MappingsContainer!.MappingsForGame!, new ConstantsTable(provider));

        var names = CsvTables.Current([.. CsvTables.ReadTags(provider)])
            .Where(tag => tag.Table == "GameplayAbility" && slotted.Contains(tag.NetId))
            .Select(tag => tag.Name)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        Assert.Equal(681, names.Length);

        var read = names
            .Select(name => assets.TryGetValue(name, out var asset) ? ClassDefaults.Load(asset.ObjectPath, provider) : null)
            .OfType<CUE4Parse.UE4.Assets.Exports.UObject>()
            .Select(reads.ArchetypeHeld)
            .ToArray();

        Assert.Equal(681, read.Length);
        Assert.Equal(0, read.Count(entry => entry.Inherited));
        Assert.Empty(read.SelectMany(entry => entry.Fields));
    }

    [Fact]
    public void TheSettingsHaveThePresetsThreatAndDungeonModifiers()
    {
        var settings = Export.Loaded.Settings;

        Assert.Equal(28, settings.EffectCalculationPresets.Count);
        Assert.Equal(0.2, settings.EffectCalculationPresets["HeroPhysicalAutoAttack"].DefaultSpread);
        Assert.True(settings.EffectCalculationPresets["HeroPhysicalAutoAttack"].Flags["CanMiss"]);

        Assert.Equal(0.97, settings.Threat!.ThreatDecayMultiplierPerTick);
        Assert.Equal(2000, settings.Threat.HealThreatRange);
        Assert.Equal(5000, settings.Threat.SecondaryThreatMaxDistance);
        Assert.Equal(0.5, settings.Threat.NonTankThreatGenerationScaler);

        Assert.Equal(9, settings.AiGlobals!.DefaultCCCooldown);
        Assert.Equal(2, settings.AiGlobals.CCAbilityPadding);
        Assert.Equal(2, settings.AiGlobals.InterruptAbilityPadding);
        Assert.Equal(4, settings.AiGlobals.DefaultAILockoutDurationForCCInterrupts);

        Assert.Equal(1.4, settings.PartyScaling!.HealthScale4p);
        Assert.Equal(1.8, settings.PartyScaling.HealthScale5p);
        Assert.Equal(1.2, settings.PartyScaling.HolyTrinityNerf["HolyTrinityNerf.EnemyHealthModifier.Level0.Multiplier"]);
        Assert.Equal(0.25, settings.PartyScaling.HolyTrinityNerf["HolyTrinityNerf.NoHealerBonus.PlayerLifeStealAdded"]);
        Assert.Equal(0.5, settings.PartyScaling.HolyTrinityNerf["HolyTrinityNerf.NoTankBonus.DefensiveActiveThreatMultiplier"]);

        Assert.Equal(1728, settings.DungeonModifiers["StormShield.BaseDamage"]);
        Assert.Equal(1.05, settings.DungeonModifiers["Ultimatum.BossBoost.DamageScaler"]);
        Assert.Equal(7, settings.DungeonModifiers["AbilityUnlock.Level"]);
        Assert.DoesNotContain(
            settings.DungeonModifiers.Keys,
            key => key.StartsWith("AbilityUnlock.Pinnacle.", StringComparison.Ordinal));
    }
}
