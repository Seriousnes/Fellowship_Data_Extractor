# Ability commit, linked effects, possession order and combat event sender

Four native rules behind Sylvie's Mana, her linked damage taken reduction and her crit counter. Every address is of
build 26320967.

## Commit of a hero ability

`CRGameplayAbility::FellowshipCommitHeroAbility(out Result, ApplyGlobalCooldown, InvalidatePredictionKey,
CancelAbilityOnCommitFail, ApplyPaddingCooldownOnCommit)` is 0x1450E0060 (exec thunk 0x144FED5F0, parameter records
0x148BE1650 to 0x148BE1750). `Result` is an `ECRInitializeAbilityResult`: `OnServerCommitSuccess` 0, `OnClientActivate`
1, `OnServerCommitFailed` 2.

```
FellowshipCommitHeroAbility:                             # 0x1450E0060
    if the activation mode (+0xDC) is Authority:         # test 0x1449DE580
        if CommitAbility():                              # vtable +0x370, 0x1450E00D6
            if ApplyPaddingCooldownOnCommit: padding cooldown   # 0x1450DA320
            Result = OnServerCommitSuccess
        else:
            Result = OnServerCommitFailed
            if CancelAbilityOnCommitFail: CancelAbility()       # vtable +0x330, 0x1450E0130
    else:
        if CooldownCommitmentPolicy (+0x3C8) is CCP_OnAbilityCommit: ApplyCooldown()   # vtable +0x3B0
        if ApplyPaddingCooldownOnCommit: padding cooldown
        Result = OnClientActivate
    if ApplyGlobalCooldown: global cooldown              # 0x1450E2870
    if InvalidatePredictionKey: prediction key invalidated   # 0x1449DE5F0
```

The engine's `CommitAbility` (0x1449DAE00) runs `CommitCheck` (vtable +0x388, the cooldown and cost checks) and then
`CommitExecute` (vtable +0x390).

```
CRGameplayAbility::CommitExecute:                        # 0x1450DCB70
    CCP_OnAbilityCommit (0): ApplyCooldown(), ApplyCost()   # engine 0x1449DB0E0
    CCP_Manual (1), CCP_OnAbilityEnd (2): ApplyCost()       # vtable +0x3C0, 0x1450DCBA6

CRGameplayAbility::ApplyCost:                            # 0x1450D9F60
    if the owner has an active effect granting a tag of BypassCostProcs (+0x418):   # 0x1450E1F90
        each entry with ConsumeProcEffectWhenUsed removes the owner's effects for its tag   # 0x144A20810
    else:
        CostGameplayEffectClass (+0x1A8) applied to the owner   # engine 0x1449D9070, getter 0x1449DDDF0 at +0x3A0
```

`ApplyCost` (vtable +0x3C0) has three callers on an ability: the engine's `CommitAbilityCost` (0x1449DAFCA), the
engine's `CommitExecute` (0x1449DB13E) and `CRGameplayAbility::CommitExecute` (0x1450DCBA6). The cost effect getter
(vtable +0x3A0) has four: `ApplyCost` (0x1449D9090), the engine's `CheckCost` (0x1449DACD4), the targeting ability's
cost lookup (0x1450EC1FD) and the tooltip cost reader (0x1452344F0). An ability's cost is therefore spent at its commit.

### Targeting ability

`CRGameplayAbilityTargeting_HeroSelection` (vtable 0x148BE54D0) commits itself before the ability it targets for
activates.

- `CheckCost` (0x1450EB220) tests the cost effect of the main ability: 0x1450EC180 finds the spec with the same input
  ID without bit 16 and calls its default object's cost effect getter. An input for an ability with too little of its
  resource therefore fails at the targeting ability.
- `CommitExecute` (0x1450EB940) runs the base body for the targeting ability's own cost class, then activates the main
  ability with the acquired target (0x1450EBB38).

### Nettlebolt

GA_Mosse_CastedSingleTargetProjectile has `CostGameplayEffectClass` GE_Mosse_CastedSingleTargetProjectile_ManaCost and
`TargetingAbility` `CRGameplayAbilityTargeting_HeroSelection`. Its activation runs `K2_CommitGlobalCooldown` (ubergraph
979) and `ServerStartCasting` (1034). Its one `FellowshipCommitHeroAbility(false, false, true, false)` call is at
ubergraph 3842, on the cast task's `OnFinished` (4869, 4165, 4293). The Mana cost is spent there, at the cast's end. A
failed commit cancels the ability with no projectile.

## Order at a cast's end

The cast effect's removal handler (0x14511EFC0) runs at the end of `CRCastingGameplayEffect`'s duration.

```
finished (+0xFD) = true
end montage routine                                      # 0x145120770
EndTask()                                                # 0x14511F001, 0x1443B8770, OnDestroy 0x145120190
    the character's cast end delegate (+0x6A0) broadcast # 0x1451202B7
OnFinished.Broadcast()                                   # +0x90, 0x14511F011
```

The combat logger binds its cast end handler (0x145295790) to the character's delegates at +0x6A0 and +0x6B8, and its
cast start handler (0x145294C90) to those at +0x6D0 and +0x6E8 (0x145293DC8 to 0x145293E8E). The cast task's `Activate`
broadcasts the cast start delegate at 0x14511BF74. Each handler fills its record's unit frame (record +0x118) from the
source's live attributes (0x14528DC10, unit frame fill 0x14528E7C0 called at 0x14528DDB4).

- `ABILITY_CAST_SUCCESS` of a cast is written before the Blueprint's `OnFinished`. Its Resources are those before a
  cost spent in `OnFinished`.
- That cost is in the next line of the caster. For a cast queued behind it, the line is the next cast's
  `ABILITY_ACTIVATED` (component listeners at +0x12D8, broadcast by the `NotifyAbilityActivated` override 0x1452D7E80,
  handler 0x145294750) or `ABILITY_CAST_START`.

## Linked effects

`CRLinkedEffectComponent` (static class body 0x14502F880, size 0x40, constructor 0x145030020, vtable 0x148C495C0)
overrides one virtual of `GameplayEffectComponent`: `OnActiveGameplayEffectAdded` (+0x2D0, 0x1450BEF10).

| Member | Offset | Constructor value |
| --- | --- | --- |
| `ShouldChildrenRemoveLinkedOnDestroy` | +0x28 | true |
| `ShouldParentRemoveLinkedOnDestroy` | +0x29 | true |
| `ShouldChildrenUpdateLinkedStackCount` | +0x2A | false |
| `ShouldParentUpdateLinkedStackCount` | +0x2B | false |
| `AdditionalEffectsToApply` | +0x30 | empty |

The constructor stores the four flags with one instruction, `mov dword ptr [rbx+28h],101h` (0x14503003D). An entry of
`AdditionalEffectsToApply` is 0x70 bytes: `EffectClass` +0x00, `RequiredSourceTags` +0x08, `ApplyTo` +0x28,
`RequiredTargetTags` +0x30, `BannedSourceTags` +0x50.

```
OnActiveGameplayEffectAdded(container, parent):          # 0x1450BEF10
    without authority (container +0x118): return true
    if ShouldParentRemoveLinkedOnDestroy: parent.OnEffectRemoved (+0x348) += removal handler   # 0x1450BEFAD
    if ShouldParentUpdateLinkedStackCount: parent.OnStackChanged (+0x360) += stack handler     # 0x1450BEFFC
    context.handles (+0xA0) += parent's handle
    for each entry:
        entry passes when every RequiredSourceTags tag is in the parent spec's CapturedSourceTags (+0x60),
            every RequiredTargetTags tag is in its CapturedTargetTags (+0xE8),
            and no BannedSourceTags tag is in the source tags          # 0x1450EB070, called at 0x1450BF0EA
        linked spec from the parent's spec and context                  # 0x144A802C0
    for each linked spec:
        ApplyTo Target: applied to the parent's owner (container +0x110)
        ApplyTo Source: applied to the context's source character
        ApplyGameplayEffectSpecToSelf                                   # vtable +0x6B0, 0x1450BF316
        context.handles += linked handle
        if ShouldChildrenRemoveLinkedOnDestroy: linked.OnEffectRemoved += removal handler      # 0x1450BF374
        if ShouldChildrenUpdateLinkedStackCount: linked.OnStackChanged += stack handler        # 0x1450BF3A3

removal handler:                                         # 0x1450BF520
    for each handle of the removed effect's context: RemoveActiveGameplayEffect(handle, 1)   # vtable +0x6B8
```

- The engine calls the override from `InternalOnActiveGameplayEffectAdded` (0x144A80A10), for a new active effect. A
  stack application of an existing effect has no component call. The tags of an entry are therefore tested once for each
  new active parent.
- `CapturedSourceTags` has the instigator's owned tags from the creation of the parent's spec (`CaptureDataFromSource`
  0x144A6F7D0).
- The removal handler runs for an expiry and for a removal. With the constructor values, the parent's end removes each
  linked effect, and a linked effect's end removes the parent.
- The stack handler is 0x1450C3CB0.

GE_Mosse_BlueButterfly_SelfBuff (1486) has one entry: GE_Mosse_Talent_BlueFlutterflyTargetBonus_DamageTakenReduction
(2291), `ApplyTo` `Target`, `RequiredSourceTags` `Talents.Mosse.BlueFlutterfly.TargetBonus`. Its component states no
flag, and 1486 has no `StackingType`. Each application of 1486 from a spec made with the tag on Sylvie applies 2291 to
her, and 2291 is on her for the life of that 1486.

## Abilities and talents at a hero's possession

`APlayerController::OnPossess` (0x143DACCF0) calls the pawn's `PossessedBy` (vtable +0x7B8) at 0x143DACD6F and
`APawn::DispatchRestart` (0x143D0F130) at 0x143DACF04. `DispatchRestart` calls `Restart` (vtable +0x7D8), or
`PawnClientRestart` (+0x7E0, 0x143D267E0), whose first call is `Restart`.

```
PossessedBy:                                             # hero 0x145315C60, base character 0x1452F1600
    InitAbilityActorInfo(character, character)           # 0x1452F1624
    under authority: AddCharacterAbilities()             # vtable +0xAC0, 0x1452F16D1

AddCharacterAbilities:                                   # hero 0x14530DF40
    once (+0x918), under authority
    the hero's ability lists (+0xE20, +0xE18) through the give helper   # 0x145311AA0
    each class of Abilities (+0x8E8): GiveAbility        # 0x14530E18A
    base body: startup effects, +0x918 = true            # 0x1452E7BA0, 0x1452E7D87

Restart:                                                 # hero 0x145317420
    EquipmentComponent (+0xF40) loadout setter           # 0x14531759E
    TalentComponent (+0xF60) loadout setter              # 0x1453175AD, 0x145446510
        under authority: talent application              # 0x1454465CE, 0x1454456A0
            one talent: tags to the component, abilities given   # 0x145440BC0, 0x145440CA9, 0x145440F63
```

The TalentComponent's setter has one caller, and the component has no loadout before it. A passive of the hero's
`Abilities` list activates inside its `GiveAbility` (`OnGiveAbility` 0x1450E3970, `TryActivateAbility` at
0x1450E39B8), so it runs before any talent tag is on the hero.

GA_Mosse_Passive_Butterfly_Monitor is the first class of BP_Hero_Mosse's `Abilities`. Its `K2_ActivateAbility` starts
`TickAsync(0, 10000000, TickAtStart true)`, and the task broadcasts `OnTick` inside `Activate` (0x14511D33F). On a tick
with `HasButterflies` false and the owner alive (`IsAlive`, virtual +0xA10, 0x144F3AC00: the dead flag at +0x92D is 0),
the graph sets `HasButterflies`, makes a spec of each flutterfly's effect and applies it (ubergraph 50 to 870). A tick
with `HasButterflies` true and the owner dead clears the flutterflies and the flag (2025, 15).

- The 1486 from spawn has a spec made before the talents, so its linked 2291 is left out.
- The monitor applies 1486 again on the first tick with Sylvie alive after a death. That spec has her talent tags.

## Sender of the combat events

The base character's virtual at vtable +0xB20 (0x1452E4900) sends a gameplay event to the character's own component
(+0x8E0) with `HandleGameplayEvent` (0x144A12590 at 0x1452E4B40), under authority. The payload's object has a copy of
the health change info.

The health change notification (0x1450E3600) calls the target character's virtual +0xB18 (0x1450E3783) and then the
source character's +0xB20 (0x1450E379B). The source character is the avatar of the spec's instigator component
(calculation context +0x378 and +0x380). The notification runs at the end of the damage execution (0x1450DD85F) and of
the healing execution (0x1450DEE30), before the health change event to the meters and the combat log (0x1450DD872,
0x1450DEE54): once for an instant effect's application, and once for each tick of a periodic effect.

| Info | Tag |
| --- | --- |
| flag 0x20 of the byte at +0x15 | `Event.Immune` |
| flag 0x40 of the byte at +0x15 | `Event.Reflected.Outgoing.Healing` |
| `TotalHealthChange` (+0x10) under 0, flag 0x01 of +0x15 | `Event.Damage.CriticalHit.AutoAttack` for a crit, else `Event.Damage.AutoAttack` |
| `TotalHealthChange` under 0, flag 0x02 of +0x15 | `Event.Damage.CriticalHit.Ability` for a crit, else `Event.Damage.Ability` |
| `TotalHealthChange` under 0, flag 0x04 of +0x15 | `Event.Damage.CriticalHit.DoT` for a crit, else `Event.Damage.DoT` |
| `TotalHealthChange` 0 or more, flag 0x01 of +0x14 | `Event.Healing.CriticalHit` for a crit, else `Event.Healing` |
| `TotalHealthChange` 0 or more, flag 0x02 of +0x14 | `Event.Healing.CriticalHit.HoT` for a crit, else `Event.Healing.HoT` |
| `TotalHealthChange` 0 or more, no flag of +0x14, `HitType` 1, 2 or 7 | `Event.Damage.Missed`, `Event.Damage.Parried`, `Event.Damage.Dodged` |

A crit is `HitType` (+0x38) 4, `CriticalStrike`, or 5, `GrievousCriticalStrike`. The rows are tested in the table's
order (0x1452E49D3 to 0x1452E4B34). The tag globals are 0x14A3CA900 (`Event.Damage`) to 0x14A3CA980, 8 bytes each in
the order of the literals from 0x148D40360.

- **Damage.** `TotalHealthChange` is the negative of the health damage plus the absorbed damage. A crit absorbed in
  full sends its crit tag.
- **Heal.** The healing driver (0x1450DE250) sets the heal flag for a calculated heal above 0 (0x1450DE72A): 0x02 for
  an effect of the `Infinite` or `HasDuration` policy with a period above 0 (0x1450DE36C to 0x1450DE38D), else 0x01.
  `TotalHealthChange` is the calculated heal (0x1450DEC19). `OverHealOrOverKillAmount` (+0x6C) is worked out after it
  from Health and MaxHealth (0x1450DED34 to 0x1450DEE20), so a heal of overheal alone sends the same tag.
- **Heal roll.** The driver rolls for a crit chance value above 0 (0x1450DE41C, roll 0x145108350 at 0x1450DE4DF). A
  result of 5 gives `HitType` 4, or 5 with CritChance above 1 (0x1450DE4E4 to 0x1450DE515). Each tick of a periodic
  heal has its own roll.
- **`EffectLogic.NoLogging`.** An effect with this asset tag has no notification and no event (tests at 0x1450DD5CF and
  0x1450DEC79). GE_Mosse_SharedHealthBuff_HealthDistributer_Heal and GE_Mosse_SharedHealthBuff_HealthDistributer_Damage
  have it.
- **Absorption.** An absorption effect's pool comes from its component with no execution (`docs/damage-absorption.md`),
  so its application sends no event.
- The sender's other callers are two immunity paths with flag 0x20 (0x145226FBF, 0x1452EF173) and one execution
  (0x145108EB3). The attack table is rolled in the damage driver (0x1450DD0D0) and the healing driver alone.

`Event.Damage.CriticalHit` is the parent of the three damage crit tags, and `Event.Healing.CriticalHit` the parent of
`Event.Healing.CriticalHit.HoT`. `WaitForCombatEvents` binds a tag with its child tags unless `OnlyMatchExact`
(`docs/movement-tick-and-event-tasks.md`).

### Seized Opportunity

GA_Trait_Passive_CritsToIncreasedCritRating starts `WaitForCombatEvents(self, {Event.Damage.CriticalHit,
Event.Healing.CriticalHit}, null, OnlyTriggerOnce false, OnlyMatchExact false, OnlyFromCurrentLife true)` (ubergraph
928). Each event applies the counter effect in the same call (391 to 502). At the threshold the graph removes the
counter, ends the task, applies the buff and waits `Cooldown` with `WaitDelayCR(Cooldown, false)` before a new task
(10 to 354, 1203).

`OnlyFromCurrentLife` is the test 0x145246590 in the task's handler (0x1451275B0): the effect context's
`CachedInstigatorLifeIndex` (+0x84) equals the character's life index (+0xAD8). A crit of an effect made in an earlier
life of the character has an event and no counter application.
