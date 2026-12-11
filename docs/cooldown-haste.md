# Cooldown Haste scaling

Ability, relic power and weapon power documents state how Haste, Cooldown Reduction and Cooldown
Recovery reach a cooldown. The game text calls Cooldown Recovery "Cooldown Acceleration".

The documents carry the following fields:

- **`cooldownDurationScalesOff`**: the attributes the cooldown's duration calculation reads when the
  cooldown starts.
- **`cooldownTimeRateScalesOff`**: the attributes the hero's time rate modifiers add to the cooldown
  while it runs.
- **`cooldownHasteGrantedBy`**: the talents and legendary powers granting the tag that lifts the
  ability above one charge, onto a charge effect with Haste in its time rate.
- **`cooldownAccelerationGrantedBy`**: the augmentations whose granted effect adds Cooldown Acceleration
  to every cooldown in the ability's category.
- **`castTimeScalesWithHaste`**: `CRGameplayAbility.ScaleTimeWithHaste`. The codex divides the cast
  time by 1 plus the Haste percentage when it is set.

A cooldown with `Haste` in either list scales with Haste. The list holding it says where Haste enters,
and the two placements compound differently.

## Whether an ability has a cooldown

`cooldown` is the duration `UCRGameplayAbility::ApplyCooldown` starts for a character holding no talents.
An ability has one when all of these hold:

1. `CooldownDuration` evaluates above 0. A `Value` the asset omits is the constructor's 0.

   | `Curve.RowName` | `Curve.CurveTable` | `RegistryType` | Result |
   | --- | --- | --- | --- |
   | None | | | `Value` |
   | set | set | | `Value` times the table's row |
   | set | None | set | `Value` times the row in the files that registry scans |
   | set | None | None | invalid, so no cooldown |

2. `CooldownTags` holds a tag.
3. The ability has more than one charge and a `ChargeGameplayEffectClass` with a duration, or it has a
   `CooldownEffectBaseClass`.

`AC_Hero_Gunde.csv` is under `RawDataTables/AbilityConstants` and in the Gunde plugin, and the copies
differ. `DR_AbilityConstants` scans the first and `DR_AbilityConstants_Gunde` the second, so `RegistryType`
decides which row an ability reads.

An ability whose native class has a `CooldownDuration` and which leaves it unset has the constructor's 0.
A `.Cooldown` row directly under its name that no property of the ability binds starts nothing, so the
ability has no cooldown. Earthfist Barrage is one. Its `Meiko.ChanneledHeavyDamage.Cooldown` row is 45.

A row a property of the ability binds is the cooldown. The row directly under the name of an entity whose
native class has no `CooldownDuration` is the cooldown too.

## Activation checks

`UCRGameplayAbility::CanActivateAbility` runs the cooldown check and the global cooldown check, and either
one fails the activation.

- **Cooldown check**: an active effect with a `CooldownType` asset tag granting one of the ability's
  `CooldownTags` or `Cooldown.Padding`. A `CooldownType.Padding` effect blocks an ability with
  `BlockedByPaddingCooldown`, false in the constructor.
- **Global cooldown check**: the owner's tags against the tags the ability's own
  `GlobalCooldownGameplayEffectClass` grants. An ability with no class passes, and so does an ability with
  the tag `AbilityLogic.IgnoreGlobalCooldown`.

`ApplyCooldown` also applies `PaddingCooldownEffectBaseClass` for `PaddingCooldownDuration`.

## Timing effect

An ability with more than one charge recharges on its charge effect, and every other ability cools down
on its cooldown effect. `CRGameplayAbility` names both classes: `ChargeGameplayEffectClass` and
`CooldownEffectBaseClass`. The charge count is the document's `charges`.

The reader takes both classes from the ability's class default object, and from its Blueprint parents
when the ability declares neither.

## Duration

A cooldown effect's `DurationMagnitude` is a custom calculation. Its `CalculateBaseMagnitude` returns
the factor of the ability's `CooldownDuration`:

| Cooldown effect | Calculation | Factor |
| --- | --- | --- |
| `GE_Shared_Cooldown_HasteScale` | `GEC_CooldownReductionAndHasteMagnitude` | `(1 - CooldownReduction) / Haste` |
| `GE_Shared_Cooldown_DefaultScale` | `GEC_CooldownReductionMagnitude` | `1 - CooldownReduction` |
| `GE_Shared_Cooldown_DefaultScale_NoCooldownRecovery` | `GEC_CooldownReductionMagnitude` | `1 - CooldownReduction` |
| `GE_Shared_Cooldown_Static` | `GEC_CooldownStatic` | `1` |
| `GE_Shared_Cooldown_RelicScale` | `GMMC_GemAugmentation` | `1` minus the relic gem's reduction |

`ApplyCooldown` sets the effect's duration to the factor times
`(CooldownDuration + CooldownPreAdditives) × CooldownMultipliers + CooldownPostAdditives`. A term counts
when the character holds its `RequiredGrantedTag`.

`GMMC_GemAugmentation` reads no attribute and no part of the spec. It queries every active effect in the
process for the asset tag `Gems.Relics.CooldownReduction`, and the class of the first valid effect decides
the factor:

| First valid effect | Factor |
| --- | --- |
| `GE_GemBonus_RelicCooldownReductionBonusSmall` | `1 - GemBonus.RelicCooldownReductionBonus.Small.CooldownReductionPercentage` |
| `GE_GemBonus_RelicCooldownReductionBonusMedium` | `1 - GemBonus.RelicCooldownReductionBonus.Medium.CooldownReductionPercentage` |
| Any other class, or no effect | `1` |

The query names no owner, so a relic gem bonus on one character reaches the relic cooldown of every
character in the process.

The Diamond row of `DT_GemDefinitions` grants the two effects: node 5 (`RequiredGemPower` 450) grants
`CA_GemBonus_RelicCooldownReductionBonusSmall` and node 10 (1500) grants
`CA_GemBonus_RelicCooldownReductionBonusMedium`, each with the effect in `GrantedGameplayEffects`.

An effect's application requirement is its `TargetTagRequirementsGameplayEffectComponent`. The two gem
effects have no such component, so they apply to every character. Their class defaults also have a value in
`ApplicationTagRequirements`, the engine's deprecated field of `UGameplayEffect`. The constructor and the
destructor are the only engine routines touching that field.

The character setup grants `Character.PrimaryAttribute.Strength`, `.Agility` or `.Intellect` from the hero
metadata's `PrimaryAttribute`.

`cooldownDurationScalesOff` lists the captured attributes the calculation reads on its path to the
return value. `GEC_CooldownStatic` captures `CooldownReduction` and returns the constant 1, so a static
cooldown lists nothing.

`Haste` and `CooldownRecovery` hold 1 plus the percentage, so 30% Haste is 1.3. `GE_HeroAttributesBase`
subtracts 1 from each before it reaches a time rate.

`CRChargeEffect` sets its duration calculation in C++. Its constructor (0x145099260 in 27271866) uses
`CRCooldownReductionMagnitudeCalc`, and that calculation returns `1 - CooldownReduction` (0x14509CE30).
`GE_Shared_ChargeCooldownNoHaste` and `GE_Shared_ChargeCooldownNoCooldownRecovery` state no
`DurationMagnitude`, so both have the native calculation. A document recharging on any of the three lists
`CooldownReduction`.

## Time rate

`GE_HeroAttributesBase` declares two `TimeRate` modifiers in its `CREffectAttributeGEComponent`, each
targeting the effects carrying one tag:

| Effect tag | Modifier magnitude | Attribute listed |
| --- | --- | --- |
| `EffectLogic.TimeRateInfluencedByCooldownRecovery` | `CooldownRecovery - 1` | `CooldownRecovery` |
| `EffectLogic.TimeRateInfluencedByHaste` | `Haste - 1` | `Haste` |

`cooldownTimeRateScalesOff` maps the timing effect's asset tags through that table. The timing effects
list the following attributes:

- **`CRChargeEffect`**: `CooldownRecovery` and `Haste`.
- **`GE_Shared_ChargeCooldownNoHaste`**: `CooldownRecovery`.
- **`GE_Shared_ChargeCooldownNoCooldownRecovery`**: `Haste`.
- **`GE_Shared_Cooldown_HasteScale`** and **`GE_Shared_Cooldown_DefaultScale`**: `CooldownRecovery`.
- **`GE_Shared_Cooldown_DefaultScale_NoCooldownRecovery`**, **`GE_Shared_Cooldown_Static`** and
  **`GE_Shared_Cooldown_RelicScale`**: no attribute.

`CRChargeEffect` sets its tags in C++. Its two Blueprint subclasses each record their combined tags and
the tag they remove, and `CombinedTags + Removed - Added` gives the parent's tags. Both subclasses give
`EffectLogic.System`, `EffectLogic.TimeRateInfluencedByCooldownRecovery` and
`EffectLogic.TimeRateInfluencedByHaste`.

`GE_GlobalCooldown` and `GE_Hero_Shared_PaddingCooldown` have only `EffectLogic.System`, so Cooldown
Recovery leaves out both: the global cooldown and the padding after an ability run at their own rate.

## Haste placement

`GE_Shared_Cooldown_HasteScale` divides the duration by Haste once, when the cooldown starts:
`GEC_CooldownReductionAndHasteMagnitude` captures both attributes with `bSnapshot` set. The cooldown
then runs at the Cooldown Recovery time rate. `CRChargeEffect` takes Haste into the time rate beside
Cooldown Recovery for the whole recharge.

A cooldown on `GE_Shared_Cooldown_HasteScale` divides by Haste and by the Cooldown Recovery rate in
turn. The time rate modifiers combine in C++. Cold Snap's cast pairs in issue #23 fit a single rate of
`1 + (Haste - 1) + (CooldownRecovery - 1)` on `CRChargeEffect`.

## Talents and legendary powers

An ability's `GetMaximumCharges` tests a talent tag. With the tag held, the following abilities rise
from one charge to two and recharge on `CRChargeEffect`:

| Ability | Tag | Granted by |
| --- | --- | --- |
| Heart Bloom (1075) | `Talents.Mosse.DurationalAoeHealPlacement.Charges` | Flower Power, talent 31 |
| Luminous Barrier (996) | `Talents.Vigor.SingleTargetAbsorb.Charges` | Sacred Barrier, talent 566 |
| Ironleaf Ward (116) | `Talents.Mosse.CastedSingleTargetDamageReduction.AddCharges` | Unrelenting Thicket, legendary power 609 |
| Hold the Line (975) | `Talents.Warmaster.MoveSpeedBuff.Charges` | Iron Sentinel, legendary power 625 |
| Chain Lightning (1237) | `Talents.Ink.BouncyProjectile.Charged` | Ace of Spades, talent 675 |
| Heart Splitter (2294) | `Talents.Gunde.HeavyMeleeDotBased.Charges` | Bleeding Hearts, legendary power 698 |

Luminous Barrier, Chain Lightning and Heart Splitter cool down on `GE_Shared_Cooldown_HasteScale`
without the tag. With it, Haste moves from their duration to their time rate.

`cooldownHasteGrantedBy` names the augmentation that grants the tag. An augmentation is listed when its
tag lifts the ability from one charge to more, and the ability's charge effect has Haste in its time
rate. Apocalypse rises to two charges on `GE_Shared_ChargeCooldownNoHaste`, so its talent brings no
Haste.

## Category acceleration

A Major ability's cooldown carries `CooldownType.Regular.Major`. The shipping binary declares the tag,
and it is the only category tag under `CooldownType.Regular`.

`cooldownAccelerationGrantedBy` lists an augmentation when the following conditions hold:

- An effect in its `GrantedGameplayEffects` has a `TimeRate` modifier for a tag under `CooldownType`.
- The tag's last segment is the ability's `AbilityCategory`.
- The ability has a cooldown effect.

The Monarch (blessing 705) meets them for every Major ability. Its effect,
`GE_Finesse_MajorIncreasedCooldownRecoveryPerHaste`, adds the following to the time rate of a
`CooldownType.Regular.Major` cooldown:

```text
CooldownAcceleration + min(Haste - 1, HasteThreshold) x BonusIncreasePerHasteInPercentage
```

The class defaults of `GMMC_Finesse_MajorIncreasedCooldownRecoveryPerHaste` bind `Cooldown Acceleration`,
`Haste Threshold` and `Increase Per Haste In Percentage` to rows under
`Finesse.MajorIncreasedCooldownRecoveryPerHaste` in `FinesseConstants`. Each rank has its own value:

| Row | Rank 1 | Rank 2 | Rank 3 | Rank 4 |
| --- | --- | --- | --- | --- |
| `CooldownAcceleration` | 0.03 | 0.05 | 0.08 | 0.12 |
| `HasteThreshold` | 0.5 | 0.5 | 0.5 | 0.5 |
| `BonusIncreasePerHasteInPercentage` | 0.1 | 0.1 | 0.1 | 0.1 |

The Haste term is at most 0.05, reached at 50% Haste.

Each blessing document has `constants`: the blessing's tuning rows under their full names, with one value per
rank. The Monarch's has the three rows in the preceding table.

`GMMC_Finesse_MajorIncreasedCooldownRecoveryPerHaste` subtracts 1 from its first captured attribute,
and its class defaults list no captured attribute. The blessing's text, "increased by +0.1% for every 1%
Haste", names that attribute as Haste.

## Cast time flag

`castTimeScalesWithHaste` is `CRGameplayAbility.ScaleTimeWithHaste`, read through the ability's
Blueprint parents. Every named hero ability with a cast time sets it. The codex divides a cast time by 1
plus the Haste percentage when it is set.

The cooldown follows the cooldown fields. Prickly Vine sets `ScaleTimeWithHaste` and recharges on
`GE_Shared_ChargeCooldownNoHaste`.
