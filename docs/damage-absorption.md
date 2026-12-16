# Damage absorption

`settings.json` has `damageAbsorption`: the split of one hit between the target's absorption effects
and its Health, and the amount the combat log writes for the hit. The rule is native. Every address
is from the build 26320967 shipping executable, except where a section names another build.

- **`displayText`**: the split, in words.
- **`loggedAmountText`**: the amount, hit points and absorption of the hit's combat log line.
- **`symbols`**: the symbols of both texts.
- **`effectTag`**: `EffectType.Absorption`, the tag of an effect the hit is split over.
- **`poolMagnitude`**: `SetByCaller.System.EffectAbsorptionPool`, the set-by-caller magnitude with an
  effect's pool.
- **`consumptionScalerMagnitude`**: `SetByCaller.System.EffectAbsorptionConsumptionScaler`, the share
  of absorbed damage the pool loses.
- **`defaultConsumptionScaler`**: 1, the scaler of an effect with no such magnitude.
- **`deductionCritScaler`**: `DefaultAbsorbDeductionCritScaler` of `[/Script/fellowship.CRCharacterBase]`
  in `DefaultGame.ini`.
- **`critChanceAttribute`**: `CritChance`, read from the effect's instigator.
- **`mostPasses`**: 30.

## The damage driver

The loop's and `round1`'s addresses are from the build 27271866 shipping executable.

`CRDamageCalculationBase`'s execution is 0x14508F330. It rolls the attack table, runs the source
formula once (0x1450B9EF0, called at 0x14508F5D9) and then loops:

```
taken = []; crits = {}; T = 0; A = 0; AbsorbedDamage = 0
for pass in 0..29:
    D = target formula(Raw)                              # 0x1450BA020, called at 0x14508F680
    if D <= 0: break                                     # 0x14508F698
    scale = max(DamageMitigationScale, 0)                # 0x14508F6A2 to 0x14508F6AF
    S = D * scale                                        # 0x14508F6B4
    if S <= 0: T += D; break                             # 0x14508F6B9, 0x14508F797
    rest = S
    AbsorptionPass(taken, crits, &rest, &any, &ranOut)   # 0x145096C30, called at 0x14508F6FD
    if not any: T += D; break                            # 0x14508F702, 0x14508F797
    A += S - rest; AbsorbedDamage += S - rest            # 0x14508F716 to 0x14508F73A
    T += (S - rest) / scale                              # 0x14508F720 to 0x14508F73F
    if not ranOut: T += rest / scale; break              # 0x14508F743, 0x14508F791
    Raw = Raw / PreBlock * (rest / scale)                # 0x14508F745 to 0x14508F76B
    gather the target's attributes again                 # vtable +0x2D8, 0x14508F770
    block flat = 0; block multiplier = 1                 # 0x14508F778, 0x14508F77F
Total = round1(T * DamageMitigationScale)                # 0x1450B9DE0, called at 0x14508F80D
H = max(Total - A, 0)                                    # 0x14508F818 to 0x14508F825
the source's hooks, then the target's, each on H         # 0x145086EF0 at 0x14508F873 and 0x14508F8A7
if a hook changed H: H = round1(H)                       # 0x14508F8B2, 0x1450BEA90 at 0x14508F8BA
AbsorbedDamage += the hooks' reduction of H              # 0x14508F8C8 to 0x14508F8DB
if RawDamage > 0 and H + A <= 0: hit flags = 0x20        # 0x14508F939 to 0x14508F954
```

The absorption effects take the damage after `DamageMitigationScale`, so `A`, `rest` and the pools are
in scaled damage and `T` is in damage before the scale. A scale of 0 leaves every pool unchanged.

`round1` rounds to a whole number. A value above 0 rounding to 0 is 1, and a value below 0 rounding to
0 is −1 (0x1450B9E9F to 0x1450B9EB9). The source formula and the second execution over the absorption
pass (0x145090120) round the same way.

A hook raising H adds the increase to `RawDamage` (build 27271866: 0x14508F8E4 to 0x14508F8FB).

The event amount is `-(H + A)`, and the `Damage` attribute gains H. In build 26320967 the driver is
0x1450DCF40, the event amount 0x1450DD4C8 and the `Damage` gain 0x1450DD501.

The attribute set's `PostGameplayEffectExecute` (0x1450C45C0) reads `Damage`, sets it to 0 and calls
0x1450C4DB0, and Health becomes `clamp(Health - Damage, MinHealth, MaxHealth)` (0x1450C4E2C to
0x1450C4E47).

## The absorption pass

0x1450E4BE0 takes the hit's remaining damage by pointer.

```
if target.CurrentAbsorption <= 0: return                 # character +0xD38, 0x1450E4C7C
effects = active effects with the tag EffectType.Absorption   # tag global 0x14A3C9E88, 0x1450E4D1A
sort effects by capacity, least first                    # 0x1450D4FE0, predicate 0x1450D9480
share = rest / effects.Count                             # 0x1450E4D84 to 0x1450E4D99
for effect in effects, skipping those in taken:
    any = true
    pool = target.CachedAbsorptionValuesMap[effect]      # character +0xA88, getter 0x1452EAC00
    f = ConsumptionScaler * crit factor                  # 0x1450E4E3F, 0x1450E4E4F, 0x1450E4E5E
    if pool > f * share:                                 # 0x1450E4E6A
        pool -= f * share                                # 0x1450E4E73, setter 0x1452E4DC0
        absorbed += share; taken.add(effect)
        DAMAGE_ABSORBED line of share                    # 0x1452959F0 at 0x1450E4ECC
    else:
        pool = 0                                         # 0x1450E4F0A
        absorbed += pool / f                             # 0x1450E4F06
        DAMAGE_ABSORBED line of pool / f                 # 0x1452959F0 at 0x1450E4F38
        ranOut = true; remove the effect; break          # 0x1450E4F71 to 0x1450E4F87
rest -= absorbed                                         # 0x1450E4FCB
```

Capacity is `pool / (ConsumptionScaler * crit factor)`. The effects are in capacity order, so a pass
either ends an effect at its first step or gives every effect the share.

The crit factor is 0x1450D90F0. It is rolled once for each effect and hit and kept in a map of the
hit. The instigator is the effect context's `GetInstigator`. With `c` the instigator's `CritChance`,
the factor is `DefaultAbsorbDeductionCritScaler` (character +0xCF8) with chance `2c / (1 + c)`
(0x1450D934E to 0x1450D937C) and 1 otherwise. An effect with no instigator character has the factor 1.

The setter 0x1452E4DC0 writes the pool to the effect's `SetByCaller.System.EffectAbsorptionPool`
magnitude (tag global 0x14A3CA668) and sets `CurrentAbsorption` to the sum of the pools.

## The pool of an effect

`CRAbsorptionEffect`'s constructor (0x1450E67B0) creates a `CRAbsorbEffectComponent` and an asset tag
component with `EffectType.Absorption`. The component's class is 0x144F2E4C0, its size 0x3F0 and its
vtable 0x148ADC220.

| Member | Offset | Constructor value | Where |
| --- | --- | --- | --- |
| `UseAbsorptionMultipliers` | +0x28 | true | 0x144F2F00D, in the constructor 0x144F2EFF0 |
| `UseAscensionScaling` | +0x29 | true | 0x144F2F00D |
| `CasualPowerScaling` | +0x2A | `CasterStats` | 0x144F2F01A |
| `AbsorbMagnitude` | +0x30 | | |
| `AbsorbConsumptionScaler` | +0x210 | | |

`ECRHealAndShieldScaling` is `CasterStats` 0, `FixedAmount` 1 and `TargetHealth` 2 (0x148C773D8). A cooked
component states a member only where it differs from the constructor's value.

`FGameplayEffectSpec::SetupAttributeCaptureDefinitions` (0x144A8FC80) calls each effect component's
virtual +0x2F8 (0x144A8FE9F). The absorb component's (0x1450BBDC0) adds the capture definitions of both
magnitudes, so an `AttributeBased` `AbsorbMagnitude` has the attribute of the spec's creation.

### A new active effect

`InternalOnActiveGameplayEffectAdded` (0x144A80A10) calls the virtual +0x2D0 of each component of a new
active effect (0x144A80A72). The absorb component's is 0x1450BE9B0, and its work is under authority:

```
bind the removal handler to the effect's OnEffectRemoved          # 0x1450BEA16, handler 0x1450BF430
M = AbsorbMagnitude of the effect's spec                          # 0x1450BEA3C, 0 for a missing SetByCaller
CrAddOnAbsorbValue(Handle, M, UseAbsorptionMultipliers,
                   UseAscensionScaling, false, true)              # 0x1450BEA67
S = AbsorbConsumptionScaler of the effect's spec, default 1       # 0x1450BEA9B
SetByCaller.System.EffectAbsorptionConsumptionScaler = S          # 0x1450BEAE2, on the active effect's spec
```

A `ScalableFloat` or `AttributeBased` scaler of 0 or less writes no magnitude (0x1450BEAD2).

### `CrAddOnAbsorbValue`

`CrAddOnAbsorbValue(Handle, Value, UseAbsorbMultipliers, UseAscensionScaling, CapToOriginalValue,
UpdateOriginalValue)` is 0x14521BE40 (exec thunk 0x144F5C810). The target is the avatar of the handle's
component and the instigator is the effect context's `GetInstigator`. Both are `CRCharacterBase`, and the
routine adds nothing with either missing (0x14521BE9E, 0x14521BF56).

```
V = Value
if UseAscensionScaling and the instigator's owned tags have no HeroModifier.ReduceHealingAndAbsorb
   and the game state is no Stronghold:                           # 0x14521BF64 to 0x14521BFBC
    V *= row of GlobalAscensionReduceAbsorptionScalerKey          # 0x14521BFCF, getter 0x1450CDB10
if UseAbsorbMultipliers:
    V *= target IncomingAbsorptionMultiplier                      # virtual +0xA20, 0x14521BFEA
    V *= instigator OutgoingAbsorptionMultiplier                  # virtual +0xA28, 0x14521BFFA
    V *= 1 + instigator Expertise, for a CRFellowshipCharacter    # 0x14521C02A to 0x14521C037
    V *= power scale(instigator, target, CasualPowerScaling)      # 0x14521C06D, routine 0x145362710
pool = pool before + V                                            # getter 0x1452EAC00, 0x14521C099
if CapToOriginalValue:
    pool = clamp(pool, 0, SetByCaller.System.EffectOriginalAbsorption)   # 0x14521C0B5 to 0x14521C0C1
if UpdateOriginalValue:
    SetByCaller.System.EffectOriginalAbsorption = pool            # 0x14521C0E1, tag global 0x14A3CA678
target pool of Handle = pool                                      # setter 0x1452E4DC0, 0x14521C0F4
```

- **`IncomingAbsorptionMultiplier`, `OutgoingAbsorptionMultiplier`**: `CRBasicAttributeSet` +0x288 and
  +0x298 (getters 0x1452EC3E0, 0x1452ECAD0). The constructor value of each is 1 (0x1450BBA88,
  0x1450BBAA3).
- **Expertise**: `CRHeroAttributeSet` +0x58 (0x145310E20).
- **Ascension row**: `GlobalAscensionReduceAbsorptionScalerKey` (globals +0x360) is
  `Ascensions.ReducedHealingAndAbsorb.WhenNotApplied.AbsorbScaler` in `[/Script/fellowship.CRAbilitySystemGlobals]`
  of `DefaultGame.ini`. The row is 1.0. The tag global is 0x14A3CA520 and the Stronghold test is
  `IsInStronghold` (0x14523D200).
- **`CasualPowerScaling`**: read from the effect's `CRAbsorbEffectComponent` (0x145210FA0, 0x14521C05D).

The pool is a `float` with no rounding. The setter (0x1452E4DC0) has the pools in
`CachedAbsorptionValuesMap` (character +0xA88), keyed by the active effect's handle. A value of 0 or less
removes the handle's entry.

### The power scale

0x145362710 takes the instigator, the target and an `ECRHealAndShieldScaling` member. The healing gather
calls it too (0x1450DB9C6).

- With `CasterStats` the scale is 1 unless the target is a hero and the game state's
  `IsPowerScalingActive` (vtable +0x848) is true.
- `CRGameStateDungeon`'s `IsPowerScalingActive` (0x1453543D0) is true for a `DungeonGameMode` (+0x45C)
  other than `QuickPlay`, with a profile for the mode in `ConfigPerGameMode` of
  `[/Script/fellowship.CRPowerScalingSettings]`, at a `CurrentDungeonDifficulty` (+0x458) of the
  profile's `HighestDungeonDifficultyToScaleAt` or less (0x1453632C0).
  `Hero.PowerScaling.HighestDungeonDifficultyToScaleAt` is 20.
- With power scaling active and two heroes, the `CasterStats` scale is
  `f(target) x target CasualHealthScaling / (f(instigator) x instigator CasualDamageScaling)`.
  `f` is `MaxHealth / CasualHealthScaling / BaseHealth` (0x1453625E0). `CasualDamageScaling` and
  `CasualHealthScaling` are `CRHeroAttributeSet` +0x238 and +0x248.
- `FixedAmount` has the target's `CasualHealthScaling`, and `TargetHealth` has 1.

### The end of an effect

The removal handler (0x1450BF430) reports a pool above 0 to the meters (0x14527BB90) and removes the
handle's entry (0x1452E4C10).

### An application on a stack

`ApplyGameplayEffectSpec` (0x144A6A660) calls `InternalOnActiveGameplayEffectAdded` for a new active
effect and `OnStackCountChange` (0x144A86B80) for an application on a stack (0x144A6B6B8 to 0x144A6B6E2).
`OnStackCountChange` calls no effect component. The absorb component binds `OnEffectRemoved`
(effect +0x348) and has no listener on `OnStackChanged` (effect +0x360).

An application on the stack of an absorption effect therefore:

- leaves the pool at its value before the application, because the pool is keyed by the handle and
  the stack has the same handle;
- restarts the duration under `StackDurationRefreshPolicy`;
- replaces the spec (0x144A6A93B), so `SetByCaller.System.EffectAbsorptionConsumptionScaler` is the new
  spec's. A spec with no such magnitude has the pass's default of 1 (0x1450E4DB0, read 0x1450E4E3F).

`effect-stacks.md` has the stack rule. The other writers of a pool are the natives
`AuthRemoveAbsorptionByHandle` (exec thunk 0x144F871D0) and `AuthUpdateAbsorption` (0x144F87260) of
`CRCharacterBase`, and the absorption pass.

`CrGetRemainingAbsorbValue(Handle)` (0x145222400) is the handle's pool. `ApplyExternalEffectSpec`
(0x145216BF0) applies a spec to each target of the target data through the target data's
`ApplyGameplayEffectSpec`.

### Sylvie's absorption effects

Both effects state `AbsorbMagnitude` and `AbsorbConsumptionScaler` alone, so each has
`UseAbsorptionMultipliers` true, `UseAscensionScaling` true and `CasualPowerScaling` `CasterStats`.

Natural Protector, effect 2240 (`GE_Mosse_Talent_TargetAbsorb`, `AggregateByTarget`, `StackCountMax` 1):

- `GA_Mosse_PlacedAoeBuff` makes one spec at the cast of Safe Haven (ubergraph offset 331) and gives it to
  `BP_Mosse_PlacedAoeBuff_PlacedAOEActor`. `AbsorbMagnitude` is
  `Mosse.Talent.TargetAbsorb.IntellectCoefficient` (17.55) x Intellect with `bSnapshot`, the Intellect of
  the cast.
- The actor's `OnTryApplyEffect` applies the spec once to each target, for an instigator with the tag
  `Talents.Mosse.TargetAbsorb` (ubergraph offsets 798 to 1114).
- A new effect's pool is `17.55 x Intellect x IncomingAbsorptionMultiplier x OutgoingAbsorptionMultiplier x
  (1 + Expertise)`, times the ascension row and the power scale.
- An application on a target with the effect, from a second Safe Haven, is an application on the stack.

Unyielding Bloom, effect 2172 (`GE_Mosse_Talent_DurationalAoeHealPlacement_OverhealGivesAbsorb_AbsorbBuff`,
`AggregateBySource`, `StackCountMax` 1):

- `GA_Mosse_Talent_Passive_DurationalAoeHealPlacement_OverhealGivesAbsorb_Monitor` runs on each
  `Event.Healing` event with the effect asset tag `CustomAssetTags.Mosse.DurationalAoeHealPlacement.Heal`
  and a target passing its targeting filters (ubergraph offsets 2305 to 2536). The route has no test of the
  overheal amount.
- `cap = MaxAbsorbMainStatFraction (10) x primary attribute x (Expertise + 1)` (offsets 866 to 970).
- With no Unyielding Bloom of the owner on the target: `SetBycaller.Absorb = clamp(overheal x OverhealScaler
  (0.5), 0, cap)` and the spec is applied (offsets 1420 to 2254).
- With one: `SetBycaller.Absorb = clamp(CrGetRemainingAbsorbValue + overheal x 0.5, 0, cap)`,
  `RemoveGameplayEffectWithHandle` removes the effect, and the spec is applied (offsets 1054 to 1369).
- Each application is therefore a new active effect with the pool `SetBycaller.Absorb x
  IncomingAbsorptionMultiplier x OutgoingAbsorptionMultiplier x (1 + Expertise)`, times the ascension row
  and the power scale. The pool left of the removed effect is in `SetBycaller.Absorb`, so each application
  multiplies it by those factors again.

An absorb effect's first pool goes through the same routine. `CRAbsorbEffectComponent`'s active-effect hook evaluates
`AbsorbMagnitude` and passes it to `CrAddOnAbsorbValue` with the component's `UseAbsorptionMultipliers`. The
constructor stores true, so an absorb effect multiplies by 1 plus Expertise unless its asset has the member false. In
build 27271866 the hook is 0x1450704A0, `CrAddOnAbsorbValue` 0x1451D8770 and the constructor 0x144ED86F0.

## The hooks

Each character has a map of listeners for outgoing damage (+0xC78) and one for incoming damage
(+0xC90). A listener's virtual +0x60 takes the Health damage by pointer.

- **Stagger** (0x1452C85F0, `StaggerActorComponent` at character +0xF78): damage with the tag
  `EffectType.Environmental` or `EffectLogic.DamageIgnoreStagger` passes unchanged. The staggered part
  is `H * StaggerDamageAdditionFactor` (0x1452C87C9). `CurrentStagger` (+0x140) takes it up to
  `StaggerMaxHealthPercentage * MaxHealth` (0x1452C3540). H loses the part taken (0x1452C87FA). Each
  entry of `CachedStaggerContributions` writes a `DAMAGE_ABSORBED` line of the part times the entry's
  weight (0x1452C887C).
- **Damage redirect** (0x14527DD90): H loses `H * factor / count`, and the part is queued for the
  redirect's target with a `DAMAGE_ABSORBED` line (0x14527E080).
- **Death prevention** (0x14527E150): when H is above Health by more than 1, H becomes `Health - 1`.
- **Damage modification task** (0x145114290, `CRAbilityTask_DamageModificationTask`): the task's
  `OnDamage` handler in an ability's graph has H, and `SetDamageValue` replaces it.

Each map is keyed by an `EDamageExecutionPreApplicationPrioLevel` member: `RedirectDamage` 0,
`DelayDamage` 1, `RedirectHeal` 2, `DeathPrevention` 3. The dispatcher (0x1450D4920) runs the levels in
ascending order and the listeners of one level last registered first. Damage redirect is at
`RedirectDamage` (0x1452824D1), stagger at `DelayDamage` (0x1452CA0E7) and death prevention at
`DeathPrevention` (0x1452720B1).

### The damage modification task

The factory (0x1451115E0) takes `OwningAbility`, `IncomingDamageCharacter` (task +0x90),
`OutgoingDamageCharacter` (+0x98), `BlockOnTaskOwnerTag` (+0xA0), `CapturedSourceTagsRequirements`
(+0xA8) and `Prio` (+0xF0). Activation (0x14510F960) puts the handler in the incoming character's
incoming map and in the outgoing character's outgoing map, each under `Prio`. `damageModificationTasks`
on an ability has the four literal arguments of each call in its graph.

The handler:

```
if the ability's owner has BlockOnTaskOwnerTag: return        # 0x1451142D1 to 0x145114303
if CapturedSourceTagsRequirements is set and the hit's
   aggregated source tags fail it: return                     # 0x145114309 to 0x14511433E
task.DamageValue = H                                          # task +0xF4, 0x14511434C
OnDamage(DamagerCharacter, DamagedCharacter, H, HitType, Spec)   # 0x14511439C
H = task.DamageValue                                          # 0x1451143A9; SetDamageValue 0x145116A60
```

A lower H adds the difference to `AbsorbedDamage`, so the combat log has it in `Absorbed` with no
`DAMAGE_ABSORBED` line.

Against All Odds, the trait of The Beetle (`GA_Trait_BigBlowMitigation_Monitor`): the task has the
owner's incoming hits at `RedirectDamage` and is blocked by
`CustomGrantedTags.Trait.BigBlowMitigation.Cooldown`. For `MaxHealth * DamageMaxHealthFraction < H` the
handler sets `H - H * DamageReduction` and applies Against All Odds: Cooldown to the owner, the effect
granting the blocking tag. Both rows are read at the ability's level.

Ancestral Intervention, the trait of The Mountain (`GA_Trait_DeathPreventionWithImmunity_Monitor`):
the task has the owner's incoming hits at `DeathPrevention`. For `Health < H` the handler sets 0 and
applies its cooldown and its immunity effect.

## Actor dependency effects

An effect with a `CRActorDependencyComponent` names up to two effect classes of the native class
`CRGameplayEffectActorDependency`: `EffectAppliedToTheInstigatorOfTheMainEffect` (component +0x28) and
`EffectAppliedToTheOwnerOfTheMainEffect` (+0x30). The effect with the component is the main effect.

The driver calls a delegate of the hit's target before the attack table roll and the attribute gather
(character +0x848, called at 0x1450DD072) and one after the absorption passes (+0x860, called at
0x1450DD3B9). Both take the source's and
the target's ability system component. The component's effect-added routine (0x1452EF3E0) binds a
listener to each delegate for each named class:

- The instigator's class, on the main effect's instigator: for a hit whose source is the main effect's
  owner, the first listener (0x1452F0820) applies the class to the instigator with the main effect's
  stack count (0x1452F099F, 0x1452F0AE8), and the second removes every stack of it (0x1452E38D0,
  removal at 0x1452E398A).
- The owner's class, on the main effect's owner: for a hit whose source is the main effect's
  instigator, the first listener (0x1452F04A0) applies the class to the owner and the second removes it
  (0x1452E37F0, removal at 0x1452E38AA).

The class is therefore on its character for one hit's calculation alone, and its own duration has no
part. The end of the main effect unbinds the listeners and removes the class (0x1452EFAE0).

Lingering Concussion, the debuff of Helena's Shield Slam, names `IncomingDamageMultiplier x0.97` for
its instigator. A hit on Helena from an enemy with n stacks of Lingering Concussion takes `0.97^n`, and
a hit from any other enemy takes none of it.

A hit with the outcome `Miss`, `Parry` or `Dodge` leaves the driver before the second delegate
(`jne` at 0x1450DD1D3 to 0x1450DD4F9), so the class applied for that hit stays on its character. It then
applies to hits from every source. `Block` reaches the second delegate.

Every instigator's class has the context of the instigator's own effect, so the classes on one
character share one instigator. Lingering Concussion's class stacks by source, so the classes applied for
every enemy are one active effect on Helena, and each application adds its stacks to the stacks there.
A removal takes every stack. The class left by an avoided hit ends at the first of:

1. a hit with another outcome from any source with the main effect: its application adds its stacks, so
   that hit takes `0.97^(left + own)`, and its removal takes every stack;
2. a change of the stack count of the main effect that left it;
3. the end of that main effect;
4. Helena's death.

Consecutive avoided hits add their stacks, so the class can have more than the main effect's 5 stacks.

In build 27319798:

| What | Where |
| --- | --- |
| Delegate calls, before the roll (+0x848) and after the absorption passes (+0x860) | 0x14508E03C, 0x14508E3BB |
| Avoided hit's branch past the second delegate, flag for `EHitType` 1, 2 and 7 | `jne` 0x14508E17E to 0x14508E527; test 0x14508E0CD to 0x14508E0E2 |
| Component's effect-added routine | 0x1452ACF30 |
| Instigator listeners, apply and remove | 0x1452AE2B0, application at 0x1452AE57F; 0x1452A0BC0 |
| Main effect's removal, and its stack change | 0x1452AD620, 0x1452AD720 |
| Stacked magnitude of `MultiplyCompound`, `powf(m, stacks)` | 0x144A420D0 |
| Stack lookup by the context's instigator | 0x144A12500 |

## The combat log line

The driver calls 0x14527C080, and that calls the combat log writer 0x145296FB0 before the `Damage`
attribute is applied. For damage the writer fills the record this way:

| Field | Value | Where |
| --- | --- | --- |
| `Absorbed` | `AbsorbedDamage`, truncated | 0x145297613 |
| `Amount` | `clamp(abs(event amount) - CurrentAbsorption, 0, Health - MinHealth)`, truncated | 0x1452976FD to 0x145297732 |
| hit points | `Health - Amount`, truncated | 0x14529772D, 0x145297736 |
| absorption | `CurrentAbsorption`, read after the pass | 0x1452976E7 |
| `OverAmount` | −1 while hit points are above 0, otherwise `abs(event amount) - Absorbed - Amount` | 0x145297744 to 0x14529784A |
| `Blocked` | `BlockedDamage`, truncated | 0x145297395 |
| `RawDamage` | `RawDamage`, the source formula's result, truncated | 0x14529739D |

The record's fields are `HitType`, `Amount`, `OverAmount`, `Absorbed`, `Blocked` and `RawDamage`
(reflection records 0x148AAA9B0 to 0x148AAAAD0). The `DAMAGE_ABSORBED` record's `AmountAbsorbed` is the
damage the effect absorbed (0x145295CD1).

With absorption left after the hit, the effects absorbed the whole hit, Health is unchanged, and
`Amount` is `max(Absorbed - absorption left, 0)` for a hit with no hook reduction. With no absorption
left, `Amount` is the whole hit and Health loses `Amount` minus the damage the effects absorbed. The
absorption left is the sum of every absorb pool on the target, in pool units, so an effect with an
`AbsorbConsumptionScaler` of 0.5 absorbs twice the pool it has. The absorb's class has no part in which
case a line is.

In build 27319798 the writer is 0x145252000, called from 0x14522F570 at 0x14508E885 after the health
change notification (0x14508E86F). `Absorbed` is at 0x14525266A, `CurrentAbsorption` (target +0xD38) at
0x14525274F, and `Amount` at 0x145252765 to 0x14525279A. The absorption pass is 0x145095800, and its
pool setter 0x1452A2090 sums the remaining pools into +0xD38.
