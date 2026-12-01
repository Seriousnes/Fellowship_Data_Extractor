# Hero threat targeting, Spirit points, absorbed lines and Mana lines

Four rules of the shared systems Sylvie uses. Every address is from the build 26320967 shipping
executable, read by static disassembly. Every Blueprint offset is from the listing of the named function.

## `AcquireTargets_HeroThreat`

`CRAbilityTargetingAcquisitionPolicy_HeroThreat::AcquireTargets_HeroThreat(TargetingCharacter,
SelectionPolicy, FilterCollection)` is 0x1450FB130 (exec thunk 0x145072740, parameter records from
0x148CAE9A0).

```
subsystem = CRAggroSubsystem of TargetingCharacter's world       # 0x1452C6DE0, called at 0x1450FB166
owners = subsystem.TargetToOwners[TargetingCharacter]             # 0x1452C7840, called at 0x1450FB1C6
no subsystem or no entry: no targets                              # 0x1450FB170, 0x1450FB1D3
candidates = each live object of owners                           # 0x1450FB220 to 0x1450FB25E
context = { TargetingCharacter, no transform }                    # 0x1450FB1AF to 0x1450FB1C2
FilterCollection applied to candidates with context               # 0x1450CC200, called at 0x1450FB280
SelectionPolicy set: its virtual +0x2C8 on the filtered list      # 0x1450FB32D
no SelectionPolicy: the filtered list                             # 0x1450FB358
```

### The candidates

`CRAggroSubsystem` (static class 0x144F326E0, size 0xE8, vtable 0x148AE20D0) is a world subsystem with no
reflected property and no reflected function. It has two maps keyed by a character:

| Map | Offset | Key | Value |
| --- | --- | --- | --- |
| owner to targets | +0x48 | a character with a `CRAggroComponent` | the characters of that component's threat list |
| target to owners | +0x98 | a character on a threat list | the characters with that threat list |

`AcquireTargets_HeroThreat` reads the second map. Its candidates are the characters with
`TargetingCharacter` in their threat list. A hero has no threat list of its own.

The relation adder is 0x1452C25A0 `(subsystem, owner, target)`. It needs the owner's `Role` (+0x170) to be
authority, adds the target under the owner in the first map and the owner under the target in the second.
`CRAggroComponent`'s threat add (0x145143870) calls it for a new entry of the threat list (0x145143AC1).

The threat add `(component, target, amount, additive)`:

- The threat list is at component +0x138. An entry is 0x10 bytes: the target +0, the threat +8, the world
  time +0xC. An AI character's component is at character +0xDB8.
- The call needs authority, a living `CRCharacterBase` owner (component +0x98), the component's flag at
  +0x150 clear, a living `CRCharacterBase` target other than the owner, and a hostile pair by the table at
  0x148D2CB40, indexed by each character's byte at +0x919 (0x145143967 to 0x145143988).
- A target on the list has its threat changed (0x145143BA6 to 0x145143BE7).
- A target new to a list with entries is refused while the target has
  `CharacterStatus.PauseSuccessiveThreatGeneration` (tag global 0x14A3CA228, test 0x1451439FF).
- Any other new target is an entry with the amount, and the relation adder runs.

Callers of the threat add with a hero as the target:

- **An applied effect** (0x1452EFFC0). The base character's `PossessedBy` (0x1452F1600) binds it under
  authority to the component's `OnActiveGameplayEffectAddedDelegateToSelf` (+0x1A0, 0x1452F1675) and
  `OnGameplayEffectAppliedDelegateToSelf` (+0x170, 0x1452F16B7). It reads the spec's aggregated source tags
  (spec +0x60) and the effect context's instigator:
  - `EffectLogic.NoThreatGeneration` (0x14A3C9E98) returns, and so does an instigator of an earlier life
    (0x145246590).
  - `Effect.Buff` or `EffectType.Beneficial` (0x14A3C9E68): each AI character with the effect's target on
    its threat list at a threat of 0 or more adds the instigator with 0 threat (0x1452F026C to 0x1452F0361).
  - `Effect.Debuff` or `EffectType.Harmful` (0x14A3C9E70): an AI character target hostile to the instigator
    adds the instigator with 0 threat (0x1452F0376 to 0x1452F03C9).
- **The threat execution** (0x145108410): the transient magnitude of the set-by-caller tag at 0x14A3CA5D0,
  added for the source on the target AI character (0x145108508).
- **Nearby AI characters** (0x14513CCD0): each AI character of a list without
  `CharacterStatus.DoNotReceiveThreadPropagation` (0x14A3CA230), inside a height limit and a radius, adds the
  target with 0 threat (0x14513CEDB).
- **Callers with no decode in this document**: the AI character routines at 0x1451574C0, 0x145157F30 and
  0x145158EE0, the component's forced target routines 0x145142FF0 and 0x145140A0F, and the exec thunk
  0x144F02C50.

A character leaves the maps through 0x1452C5500 (every relation of the character: the base character's
revive routine 0x1452E4C20 at 0x1452E4D4C, and the execution 0x145109400), 0x1452C5870 (the relations of one
owner: the component at 0x14513E262 and 0x145143222) and 0x1452CE280 (the component's end, 0x14513DCBA).

### The filter context

A filter takes a context of 0x48 bytes:

| Member | Offset |
| --- | --- |
| targeting character | +0x00 |
| location, 3 doubles | +0x10 |
| direction, 3 doubles, normalised | +0x28 |
| transform flag | +0x40 |

The constructor with a transform is 0x1450F4140: it stores the location and the direction and sets the flag
to 1. `AcquireTargets_HeroThreat` fills the context inline with the character and the flag 0.

The origin getter is 0x1450CE450. With the flag 1 the origin is the context's location. With the flag 0 it
is the translation of the targeting character's root component (character +0x1C0, component +0x1F0).

A filter collection is an array of 0x10 byte entries. `0x1450CC200` calls the first virtual of each filter
with the context and the list, and a filter removes the targets it fails.

- **Distance** (`AddFilter_Distance(FilterBuilder, MinRange, MaxRange)`, exec thunk 0x1450668C0, filter
  vtable 0x148CA84C0, apply 0x1450FE100). The origin is the origin getter's (0x1450FE1B2). The distance of a
  `CRCharacterBase` target (0x145239ED0) is the square root of the squared distance from the origin to the
  target's collision (component 0x1452EC380, its virtual +0x7D8). A target passes for
  `MinRange <= distance <= MaxRange` (0x1450F4B9F to 0x1450F4BDE).
- **Line of sight** (`AddFilter_LineOfSight`, exec thunk 0x145067D80, filter vtable 0x148CA85B0, apply
  0x1450FF250). With the flag 0 the test is `CRSightSubsystem` 0x1452C45C0 `(targeting character, target)`
  (0x1450FF450). With the flag 1 it is 0x1452C4FF0 `(origin, target)` (0x1450FF46C).
- **Character context** (`AddFilter_CharacterContext`, below).

### `ClosestActorSet`

`CRAbilityTargetSelectionPolicy_ClosestActorSet` (class registration 0x14506C5C0, vtable 0x148CB5B48):

- Virtual +0x2C8 (0x145105040) is the `ActorSet` rule. `Min` and `Max` are `MinNumberOfTargets` (+0x28) and
  `MaxNumberOfTargets` (+0x50), each rounded. `Min > Max`, `Max < 1` or fewer than `Min` targets gives no
  targets. `Max` or fewer targets gives every target. More than `Max` targets calls virtual +0x2D0.
- Virtual +0x2D0 (0x145103070) has the origin getter's origin (0x14510314F) and the same distance routine
  (0x1451031CC, 0x145103259). It keeps the `Max` targets of least distance. A later target takes the place
  of the kept target of greatest distance for a strictly lesser distance alone (0x145103359 to 0x14510335E).

`BP_Mosse_ProjectileTurret`'s `MainTargetSelectionPolicy` is a `ClosestActorSet` with neither count stated,
so `Min` and `Max` are the constructor's 1.

`AcquireTargets_HeroThreat(Sylvie, ClosestActorSet, filters)` therefore measures the Distance filter, the
line of sight and the least distance from Sylvie.

### `CrApplyTransformTargetingFilters`

`CRTargetingFunctionLibrary::CrApplyTransformTargetingFilters(TargetingFilters, TargetingCharacter,
Transform, TargetDataIn, TargetDataOut, PruneTargets)` is 0x14524B910 (exec thunk 0x145069000, parameter
records from 0x148CA2200). Its context has the transform's translation as the location, the transform's
forward vector as the direction and the flag 1 (0x14524B9DE). The Distance filter and the line of sight
measure from the transform.

### `AddFilter_CharacterContext`

Exec thunk 0x1450660E0, parameter records from 0x148CA51D0:

`AddFilter_CharacterContext(FilterBuilder, Alive, Targetable, Hittable, InCombat, Falling, Moving,
Mounted)`

Each of the seven is an `ECRTargetFilter_BoolState` (record 0x149F90838, members 0x148AD8070):
`MustBeFalse` 0, `MustBeTrue` 1, `Ignore` 2.

The filter (vtable 0x148CA8510) has the seven bytes at +8 to +0xE in parameter order (0x145066338 to
0x145066353). The test of one target (0x1450F49C0):

| Member | State |
| --- | --- |
| `Alive` | no `CharacterContext.Dead` (0x1452EB520) |
| `InCombat` | `CharacterContext.InCombat` on the target (0x1452EB660) |
| `Targetable` | no `Status.Untargetable` and no `CharacterStatus.Untargetable` (0x1452EEAE0), and targetable for the targeting character's team (0x1452EEC10) |
| `Hittable` | no `CharacterStatus.Unhittable` (0x1452EBB40) |
| `Falling` | 0x1452EB5C0 |
| `Moving` | 0x1452EB700 |

`CreateAoeTargetFilterCollection`'s call `(builder, AliveCheck, 1, 1, InCombatCheck, 2, 2, 2)` is `Alive`
`AliveCheck`, `Targetable` `MustBeTrue`, `Hittable` `MustBeTrue`, `InCombat` `InCombatCheck`, and `Falling`,
`Moving` and `Mounted` `Ignore`.

## Spirit points

`CRHeroAttributeSet` (character +0x1010): `Spirit` +0x88, `SpiritPoints` +0xA8, `MaxSpiritPoints` +0xB8,
`SpiritGenerationDamage` +0xC8, `SpiritGenerationHeal` +0xD8, `SpiritRefundChanceScale` +0xE8,
`SpiritRefundChanceFlatIncrease` +0xF8, `SpiritRegenRate` +0x188, `SpiritRegenPeriod` +0x198 (records from
0x148C0F080). The constructor (0x14500A430) stores 100 in `MaxSpiritPoints` and 0.5 in
`SpiritRefundChanceScale`.

### The native writers of `SpiritPoints`

- **Regeneration** (0x145309990, timer start 0x145316BD0 with the time `SpiritRegenPeriod`): for a living
  hero with `SpiritPoints < MaxSpiritPoints`, the base value becomes
  `min(SpiritPoints + SpiritRegenRate x scale x 100, MaxSpiritPoints)` (0x145309AA3 to 0x145309AE7). `scale`
  is 1. It is `TimerExpiredSpiritBonusFactor` (hero +0x1058) for a `CRGameStateDungeon` with the difficulty
  test 0x1453512D0 true, the flag at +0x64C set, its virtual +0x7C0 true and the time test 0x145351320 false
  (0x145309A1F to 0x145309A84).
- **Revive** (hero virtual +0xA68, 0x14530B180, after the base character's revive routine 0x1452E4C20): the
  base value becomes `SpiritPoints x OnReviveSpiritPointRetainFactor` (hero +0x1030) (0x14530B230 to
  0x14530B299).
- **`PostGameplayEffectExecute`** (0x1450F0BA0): after a change of `SpiritPoints` the base value becomes
  `clamp(SpiritPoints, 0, MaxSpiritPoints)` (0x1450F0D94 to 0x1450F0DDF). The value is a `float` with no
  rounding.

No native routine reads `SpiritGenerationDamage`, `SpiritGenerationHeal` or `CRNpcAttributeSet`'s
`SpiritPointValue` (AI character +0xD48, set +0x48). The readers of their name literals are the replication
routines (0x14500ACF0, 0x14503D110), the attribute list (0x1450ED110) and the `OnRep` handlers. The
executable has no literal `SetByCaller.SpiritPoints`.

### The grant for damage

`GA_Shared_Passive_SpiritMechanic` (`/Game/Abilities/Heroes/Shared/`), a `CRGameplayAbilityPassive`, waits
for the owner's `Event.Damage` combat events (`WaitForCombatEvents`, ubergraph offset 1189). The source's
event sender (hero virtual +0xB20, 0x1452E4900) sends the `Event.Damage` tags to the source's own component,
so the event is damage the owner deals.

```
TotalHealthChange < 0                                              # offset 107
Target is a CRCharacterBase                                        # offset 155
the owner passes GetSpiritGrantFilter                              # offset 239
B = SpiritPointValue(Target) x min(MaxHealth(Target), |TotalHealthChange|) / MaxHealth(Target)
    x GainFromDamageScalerRef                                      # offsets 400 to 888
GE_Shared_SpiritPointGain with SetByCaller.SpiritPoints = B        # offsets 272, 963
applied to AcquireTargets_AllPartyAndRaidMembers(owner, GetSpiritGrantFilter)   # offsets 1079, 1142
```

- `GainFromDamageScalerRef` is `Hero.SpiritPointGain.SpiritPointsFromDamageScaler`, 0.25.
- `GE_Shared_SpiritPointGain` adds `GEC_Shared_SpiritPointGainCalculation`'s magnitude to `SpiritPoints` of a
  target without `CharacterContext.Dead`.
- `CalculateBaseMagnitude` is `SetByCaller.SpiritPoints x bonus` (offsets 0 to 405). `bonus` is
  `Hero.SpiritPointGain.DungeonTimerExpiredMultiplier`, 4, for a dungeon game state with
  `DungeonTimeQualifies` false, `IsMatchInProgress` true and `DungeonCheckSpiritBonusDifficulty` true, and 1
  otherwise (`ShouldGiveDungeonTimerExpiredBonus`). The class states a capture of the target's `Spirit`, and
  the function has no read of it.

`TotalHealthChange` is the hit's event amount, the Health damage and the absorbed damage together. The
passive is the shared hero ability 1007, so the damage of each party member with it on a creature gives every
party member `SpiritPointValue x damage / MaxHealth x 0.25`.

The graph has no route for healing and no route for a death. The `Event.CommittedAbility` route (offsets
1581 to 3169) applies the Spirit of Heroism effect of the owner's role on a committed `AbilityType.Spirit`
ability.

### `GetSpiritRefundChance`

`CRFellowshipCharacter::GetSpiritRefundChance` is 0x145311670 (exec thunk 0x14509F2A0):

```
x = Spirit x SpiritRefundChanceScale                               # mulss 0x1453116BD
chance = x / (x + 1) + SpiritRefundChanceFlatIncrease              # 0x1453116CE to 0x1453116DA
```

## The `DAMAGE_ABSORBED` writer

The writer is 0x1452959F0 `(logger, damage spec, absorbing spec, target component, amount)`.

It returns with no line for:

- a logger with the byte at +0x258 clear, or the byte at +0x2C0, +0x2C1 or +0x358 set (0x145295A0F to
  0x145295A49, and again 0x145295CCA to 0x145295D08);
- a null target component (0x145295A4F).

It has no test of `EffectLogic.NoLogging` and no test of the effect's log data. It stores the absorbing
effect's class (record +0x140), the damage effect's class (+0x180) and the damage ability (+0x178,
0x145299390), and queues the record (0x1452AE960 with the record type 1).

- `AmountAbsorbed` is the amount truncated (`cvttss2si` at 0x145295CD1).
- The queue (0x1452AE960) writes the definition of each unit new to the log (callback 0x14528F330). Every
  path of that loop reaches the start of the record's own write (0x1452AED63).
- The reader's routine for the record type (0x1452AB150) resolves two units, the effect data (0x145286AB0)
  and the instigating ability and effect (0x1452AE480), and returns true on every path. The routines with a
  false return are the effect event records' (0x1452AB1F0, 0x1452AB480).

The absorption pass calls the writer with no test before it other than the logger (`CRAdvancedCombatLogServer`
of the target's world, 0x1450D4DC0) being present (0x1450E4EAF, 0x1450E4F1C).

`Absorbed` of a damage line is `AbsorbedDamage`, truncated once. It is above the sum of the hit's
`DAMAGE_ABSORBED` lines for:

- **Truncation**: each line loses its fraction.
- **Stagger hook** (0x1452C85F0): the part taken is in `AbsorbedDamage`. The lines are one for each entry of
  `CachedStaggerContributions` (component +0x188, entry 0x2A0), each with the part times the entry's weight
  (+0x298) (0x1452C881A to 0x1452C888B). A component with no entry writes no line.
- **Death prevention hook** (0x14527E150) and **damage modification task** (0x145114290): the reduction is in
  `AbsorbedDamage` and neither writes a line.

## A change of Mana

`CRBasicAttributeSet`'s virtuals (vtable 0x148AA4CE8): `PreGameplayEffectExecute` +0x2D0 is `return true`
(0x140BB4D10), `PostGameplayEffectExecute` +0x2D8 is 0x1450C45C0, `PreAttributeChange` +0x2E0 is
0x1450C4C00, and `PreAttributeBaseChange` and `PostAttributeBaseChange` are empty.

- `PostGameplayEffectExecute` reads the evaluated magnitude of an `Additive` modifier (0x1450C462B to
  0x1450C4631). For `Mana` it calls the `RESOURCE_CHANGED` writer (0x1450C49A6), sets the base value to
  `clamp(Mana, 0, MaxMana)` (0x1450C49B4 to 0x1450C4A00) and calls the character's Mana change handler with
  the magnitude (0x1450C4A41).
- `PreAttributeChange` clamps a new `Mana` value to 0 and `MaxMana` (0x1450C4CF4 to 0x1450C4D08).
- `CRManaGainCalculation`'s execution (0x1450DF530) adds the transient magnitude of `SetByCallerTags.Mana`
  (tag global 0x14A3CA5C0) to `Mana`.

None of them multiplies a change of Mana.

The `RESOURCE_CHANGED` writer (0x145297E00) takes the callback data, the current value `C` and the current
maximum `M`:

- It writes no line for the logger states of the `DAMAGE_ABSORBED` writer, for a spec with the asset tag
  `EffectLogic.NoLogging` (0x145297EC3), for a magnitude of 1e-8 or less in absolute value and for a
  modifier other than `Additive` (0x145297F02 to 0x145297F23).
- The resource type (record +0xF0) is 1 for `Mana`, 2, 3 and 5 for the hero attributes at +0x1A8, +0x1C8 and
  +0x1E8. Any other attribute, `SpiritPoints` among them, writes no line (0x145298076).
- `new = clamp(C + magnitude, 0, M)`. The amount is `round(new x 100)`, the change `round((new - C) x 100)`,
  the maximum `round(M x 100)`, and the overcap `round((magnitude - (new - C)) x 100)`, or -1 for no overcap
  (0x145298157 to 0x1452981E1).

The change of a Mana line is therefore the effect's evaluated magnitude, less the part over the maximum. The
maximum of the same line is the current `MaxMana` of that moment, the value `GetFloatAttribute(MaxMana)`
reads.

The hero attribute set calls the same writer from `PreGameplayEffectExecute` (0x1450F1820, 0x1450EA9D0).
`CRBasicAttributeSet` calls it from `PostGameplayEffectExecute`. The engine changes the attribute between the
two virtuals, so `C` of a hero resource is the value before the change and `C` of `Mana` is the value after
it, clamped by `PreAttributeChange`. The engine's order is from the engine's source and has no decode in this
document.
