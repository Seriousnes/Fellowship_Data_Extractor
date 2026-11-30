# Binary addresses: damage and healing

## Apply helpers and target terms

Decoded against **26320967**, the apply helpers and the target terms of the damage formula:

| What | Where |
| --- | --- |
| `CalculateMultiTargetDamageFalloffScaler` in this build, exec thunk 0x144F5B290 | **0x1452188B0**, `cvttss2si` 0x1452188D9, `sqrtss` 0x145218907 |
| `UGameplayAbility::ApplyGameplayEffectSpecToTarget` | 0x1449D9250 |
| `CRAbilitySystemComponent::ApplyGameplayEffectSpecToSelf` override (vtable +0x6B0), base called in the same call | 0x1452D0F50, base 0x1449FD330 |
| An instant effect executes inside `ApplyGameplayEffectSpecToSelf` | call 0x1449FD77C |
| `FellowshipMakeEffectSpec`, exec thunk 0x144FED8A0; the visual delay goes on the effect context | 0x1450E0230, 0x145244120, 0x14522CFC0 |
| `BP_FellowshipApplyGameplayEffect`, exec thunk 0x144FED1F0, worker; the last argument is the stack count | 0x1450DA840, 0x1450DF9C0, `SetStackCount` 0x144A8FC60 |
| Target formula terms: `Avoidance` (statics +0x3B0, values +0x5C, preset +0x23), `IncomingDamageMultiplier` (+0x290, +0x30), `PhysicalDamageReduction` (+0x3F8, +0x34), `MagicDamageReduction` (+0x440, +0x38), `PhysicalIncomingDamageMultiplier` (+0x488, +0x3C), `MagicalIncomingDamageMultiplier` (+0x4D0, +0x40), `AoeIncomingDamageMultiplier` (+0x518, +0x44, preset +0x29), `Armor` (+0x2D8, +0x18) | 0x145107A70, statics constructor 0x1450D5390 |

## Damage result, dot average, area actor, hero setup, loadout and ability grants

Decoded against **26320967**, the damage result, the dot average, the delay task, the area actor and the hero setup:

| What | Where |
| --- | --- |
| Damage result struct: `TotalDamage` +0x00, `MitigatedDamage` +0x04, `RawDamage` +0x08, `PreBlockDamage` +0x0C, `BlockedDamage` +0x10, `AbsorbedDamage` +0x14 | reflection records from 0x148CF15B0 |
| Blocked outcome: `max(PreBlockDamage x values +0x4C - values +0x48, 1)` | 0x145107C1D to 0x145107C37 |
| `TotalDamage x DamageMitigationScale` (values +0x64, statics +0x5A8), `MitigatedDamage` the remainder, rounded | **0x1451078C0**, `mulss` 0x145107964, `subss` 0x14510796A |
| Health change event: `MitigatedDamage` +0x70, `AbsorbedDamage` +0x74, `RawDamage` +0x78, `BlockedDamage` +0x7C | reflection records from 0x148AAE8C0; filled by the driver at 0x1450DD77F |
| Combat logger literal `ABILITY_DAMAGE` | 0x148AA7838 |
| `CrApproximateCurrentDotAverageDamage`, exec thunk 0x144F5DA50: per effect `T x (D / timer rate) / D` | **0x14521D420**, per-effect tick 0x145214E40 |
| Damage calculation virtual +0x2E8: a tick with outcome 9 and spread 0, through both formulas | 0x1450E3F40 |
| `CRAbilityTask_WaitDelay::WaitDelayCR`, exec thunk 0x144F28280; `Activate` sets a timer of `Time` (+0x90) | 0x14512E940, 0x145125D70 |
| Ability time factor: `Haste` with `ScaleTimeWithHaste` (+0x3B8 bit 0), + `AttackSpeed` - 1 with `ScaleTimeWithAttackSpeed` (bit 1) | 0x1450E06E0 |
| `CRAoeActorBase` constructor: rule `Continuous`, `ActiveFromStart` true, `ApplicationPeriod` 0, `ApplicationDelay` -1 | **0x1450C7730** |
| `ECREffectApplicationRule` | `Continuous` 0, `ContinuousWithDuration` 1, `OneOff` 2, `OverlapOneOff` 3, `RepeatingOverlapOneOff` 4, `PeriodicApplication` 5, `ContinuousInstant` 6 |
| Area actor: begin play, begin overlap, end overlap, tick, sync of applied effects, activation, end play | 0x1450CA5E0, 0x1450D0770, 0x1450D0940, 0x1450D3270, **0x1450D40D0**, 0x1450D2B00, 0x1450CBFB0 |
| `LimitToSingleApplication` removal: a count per effect class on the target's component (+0x1270) | 0x1452DAE20 |
| Hero setup grants `Character.PrimaryAttribute.Strength`, `.Agility`, `.Intellect` from the metadata's `PrimaryAttribute` (+0x31) | **0x14530A340**; tag globals 0x14A3CA280, 0x14A3CA288, 0x14A3CA290 |
| `UGameplayEffect` constructor and destructor, the only engine routines touching the deprecated `ApplicationTagRequirements` (+0x4B0) | 0x144A63AB0, 0x144A65000 |
| Engine `GiveAbility`, `ClearAbility`, `TryActivateAbility` | 0x144A11CD0, 0x144A02610, 0x144A276D0 |
| `CRGameplayAbility::OnGiveAbility`: `TryActivateAbility` under `ActivateAbilityOnGranted` (+0x3B9); `PassiveAbility` is +0x3BA | **0x1450E3970**, test 0x1450E399D |
| `CRGameplayAbilityPassive` constructor sets both flags | 0x1450E82D0, store 0x1450E82E5 |
| Component give wrapper over `GiveAbility` | 0x1452D6200 |
| Hero `Restart` override (engine `ACharacter::Restart` 0x143751E50), under authority: `EquipmentComponent` (+0xF40) then `TalentComponent` (+0xF60) | 0x145317420; calls 0x14531759E, 0x1453175AD |
| `CRGameplayAbilityPassive` vtable 0x148BE4688 differs from `CRGameplayAbility`'s 0x148BE1FB0 in one slot (+0x450); `OnGiveAbility` is +0x418 and the empty `OnAvatarSet` +0x428 | 0x1450F0F70 over 0x1450E3D70 |
| `CRAssetManager::Get`, `LoadAssetList` (vtable 0x148AF6BD0 +0x580), `RequestAsyncLoad`, `StartHandleRequests`, `CheckCompletedRequests`, `FStreamableHandle::CompleteLoad` (completed byte +0x10) | 0x1452EAA60, 0x1436E4370, 0x143FE9AE0, 0x143FEC7C0, 0x143FD5840, 0x143FD6E20 |
| `CancelAbilitiesOnCharacterDeath`, `ResetAbilitiesOnFellowshipReset` over the dungeon's ability lists (+0xD40, 0x110 bytes each) | 0x1453B7F90, 0x1453BF860; body 0x1453B7FA0 |
| Hero's own loadout change handler (flags 6) | 0x145314450 |
| `EquipmentComponent` loadout interface setter, loadout application, loadout change handler (flags 0x1A) | 0x1453779D0, 0x145376740, 0x145376A80 |
| `EquipmentComponent` asynchronous load of its augmentation assets: completed test, completion delegate | **0x14537AA80**; 0x14537AC77, 0x145376670 |
| `EquipmentComponent` augmentation application (wanted +0x528, applied +0x538, `PreloadedAugmentationAssets` +0x620), one asset's `GrantedAbilities` (+0x40) | **0x14536B990**, 0x14536A480 |
| `TalentComponent` loadout interface setter, talent application, change handler (flag 4) | 0x145446510, **0x1454456A0**, 0x1454459E0 |
| `TalentComponent` removal of one talent's grants, application of one talent (synchronous load 0x14153D2D0) | 0x1454469C0, 0x145440BC0 |
| Hero ability input by input ID: the spec with bit 16 first, else the plain spec, both with null event data | **0x145313640**; lookups 0x14531368D, 0x1453136DB |
| Hero activation of a spec with event data: a `CRGameplayAbilityTargeting` spec by `TryActivateAbility`, any other through the component | 0x145319D50 |
| Component activation with event data: null event data goes to `TryActivateAbility` | 0x1452D7440; test 0x1452D7585, call 0x1452D7730 |
| `OnGiveAbility` gives `TargetingAbility` (+0x400); the give wrapper sets bit 16 of a targeting spec's input ID | 0x1450E39E2 to 0x1450E3AC3; 0x1452D626F |
| `CRGameplayAbility::PreActivate` (vtable +0x450) writes `PreActivateTargetData` (+0x550); the engine's writes `CurrentEventData` (+0xF0) for non-null event data alone | 0x1450E3D70; 0x1449E04B0, test 0x1449E05C3 |
| `CRGameplayAbilityTargeting` (vtable 0x148BE4EE0, constructor 0x1450E8370): event data built after target acquisition, then the ability with the same input ID activated | 0x1450EB943; calls 0x1450EBAAE, 0x1450EBB38 |

## Absorption

Decoded against **26320967**, implemented in `DamageAbsorptions.cs` and written up in `docs/damage-absorption.md`:

| What | Where |
| --- | --- |
| Absorption pass: effects with `EffectType.Absorption` (tag global 0x14A3C9E88), share `rest / count`, an effect at its end removed and the pass ended | **0x1450E4BE0**; share 0x1450E4D99, compare 0x1450E4E6A, removal 0x1450E4F7C, `rest -= absorbed` 0x1450E4FCB |
| Sort of the effects by `pool / (ConsumptionScaler x crit factor)`, least first | 0x1450D4FE0, predicate 0x1450D9480 |
| Deduction crit factor: `DefaultAbsorbDeductionCritScaler` (character +0xCF8) with chance `2c / (1 + c)` of the instigator's `CritChance`, kept for each effect and hit | **0x1450D90F0**; chance 0x1450D934E to 0x1450D937C |
| `SetByCaller.System.EffectAbsorptionConsumptionScaler` (0x14A3CA670, default 1.0), `SetByCaller.System.EffectAbsorptionPool` (0x14A3CA668) | read 0x1450E4E3F; written by the pool setter |
| Character `CachedAbsorptionValuesMap` +0xA88, `CurrentAbsorption` +0xD38: getter by handle, total, setter | 0x1452EAC00, 0x1452EABF0, **0x1452E4DC0** |
| Driver loop over the absorption pass: at most 30 passes, `Raw = Raw / PreBlock x rest` before each pass after the first | 0x1450DD270 to 0x1450DD373 |
| Health damage `max(round(T x DamageMitigationScale) - A, 0)`; a hook's reduction added to `AbsorbedDamage`; event amount `-(H + A)` | 0x1450DD3E9, 0x1450DD48D, 0x1450DD4C8 and 0x1450DD6E2 |
| Hook listeners (virtual +0x60) in the character's maps +0xC78 and +0xC90: Stagger, damage redirect, death prevention | caller 0x1450D4920; 0x1452C85F0, 0x14527DD90, 0x14527E150 |
| Stagger pool add, cap `StaggerMaxHealthPercentage` (+0xF8) x MaxHealth, `CurrentStagger` +0x140 | 0x1452C3540 |
| `EffectType.Environmental`, `EffectLogic.DamageIgnoreStagger`, `EffectLogic.NoLogging` | tag globals 0x14A3C9E80, 0x14A3C9F80, 0x14A3C9F30 |
| Attribute set `PostGameplayEffectExecute`; Health `clamp(Health - Damage, MinHealth, MaxHealth)` (Health +0x58, MaxHealth +0x38, MinHealth +0x48) | 0x1450C45C0; **0x1450C4DB0**, vtable slot +0x318 |
| Health change event to the meters, and from there to the combat log writer | 0x14527C080, call 0x14527C422 |
| Combat log damage line: `Amount = clamp(abs(event amount) - CurrentAbsorption, 0, Health - MinHealth)`, hit points `Health - Amount` | **0x145296FB0**; 0x1452976FD to 0x145297736 |
| Combat log `DAMAGE_ABSORBED` line, `AmountAbsorbed` the damage absorbed | 0x1452959F0, store 0x145295CE2 |
| Damage line record: `HitType` +0x92, `Amount` +0x94, `OverAmount` +0x98, `Absorbed` +0x9C, `Blocked` +0xA0, `RawDamage` +0xA4 | reflection records 0x148AAA9B0 to 0x148AAAAD0 |
| `FGameplayEffectContextHandle` vtable: `GetInstigator`, `GetInstigatorAbilitySystemComponent`, `GetEffectCauser` (context slots +0x28, +0x30, +0x38) | 0x148947BB8; 0x1449DE200, 0x1449DE220, 0x1449DDFB0 |
| `CrAddOnAbsorbValue`: `x IncomingAbsorptionMultiplier` (target), `x OutgoingAbsorptionMultiplier` (instigator), `x (1 + Expertise)` | 0x14521BE40; 0x14521BFEA, 0x14521BFFA, 0x14521C02F |
| A second execution over the absorption pass, with the captured `DamageScale` as its damage | 0x1450DDDE0, vtable entry 0x148B806C8 |

## School and armor terms

Decoded against **26320967**, the school and armor terms of the target formula in `docs/effect-periods.md`:

| What | Where |
| --- | --- |
| Target attribute gather: one capture for each set preset flag, `Armor` +0x22, `Avoidance` +0x23, `IncomingDamageMultiplier` +0x24, `PhysicalDamageReduction` +0x25, `MagicDamageReduction` +0x26, `PhysicalIncomingDamageMultiplier` +0x27, `MagicalIncomingDamageMultiplier` +0x28, `AoeIncomingDamageMultiplier` +0x29 | **0x1450DB100**, flag tests 0x1450DB128 to 0x1450DB303 |
| School pair by asset tag, `GameplayTags` then `ParentTags`: `EffectType.Physical` first, else `EffectType.Magic` | 0x145107B1E to 0x145107BC0; tag globals 0x14A3C9E50, 0x14A3C9E48 |
| Armor term: `CRItemSettings` default object +0x38, `CalcDamageReductionFromArmorValue` of `trunc(Armor)` | 0x145107A90 to 0x145107AE9, caller of the Blueprint function 0x145020120, name global 0x14A3B1970 |

## School test and asset tags

Decoded against **26320967**, the school test of the damage formula and an effect's asset tags, implemented in
`EffectAssetTags.cs` and written up in `docs/effect-periods.md`:

| What | Where |
| --- | --- |
| Calculation context: evaluate parameters +0x08 (source tags pointer, target tags pointer), spec copy +0x70, `GetAllAssetTags` +0x308, preset row +0x328, aggregated source tags +0x330, aggregated target tags +0x350 | **0x145106850**; `GetAggregatedTags` 0x144AAAF50 called at 0x145106929 and 0x145106940 |
| Spec: `CapturedSourceTags` +0x60, `CapturedTargetTags` +0xE8, `DynamicAssetTags` +0x190 | 0x145106922, 0x145106939, 0x144A76EB0 |
| School test over the aggregated source tags: `EffectType.Physical` first, then `EffectType.Magic` | 0x145107B1E, 0x145107B6E; tag globals 0x14A3C9E50, 0x14A3C9E48; the container is the driver's `r9` at 0x1450DD27E |
| Gather: preset flags +0x25 to +0x28 over the four school captures | 0x1450DB1AB, 0x1450DB1D6, 0x1450DB201, 0x1450DB22C |
| Value defaults: reductions (+0x34, +0x38) 0, multipliers (+0x30, +0x3C, +0x40, +0x44) 1 | constants 0x147CC0F50 and 0x147F57540, stored at 0x1450DD187 and 0x1450DD195 |
| Preset row of an effect (`EffectCalculationPreset` at Def +0xAA0); the row for `Execution.UseEmptyCalculationPreset` (tag global 0x14A3C9F90) | 0x1450ECDB0; 0x149FD0140 |
| Hit flag byte: `AbilityType.AutoAttack` 0x01, periodic 0x04 or 0x02, `EffectType.Magic` 0x10 before `EffectType.Physical` 0x08, `EffectLogic.NotReflectable` 0x40, `EffectType.StaggerDamage` 0x80 | **0x145107C50**; tests 0x145107CBD, 0x145107D77, 0x145107DB0, 0x145107E16, 0x145107E71, 0x145107D1B |
| Attack table roll and spread roll `(rand() & 0x7FFF) / 32767 - 0.5` | 0x14510C4D0; 0x14510C5D0 to 0x14510C5EA |
| `FGameplayEffectSpec::GetAllAssetTags`: `DynamicAssetTags` and the Def's cached asset tags (+0xA28) | 0x144A76EA0 |
| `AssetTagsGameplayEffectComponent` load and `SetAndApplyAssetTagChanges`: parent component 0x144A9CD90, `UpdateInheritedTagProperties` 0x144A91D70, `ApplyTo` 0x144A6B880 | 0x144AAFE60, 0x144AB4390 |
| `ApplyTo`: an empty target container takes `CombinedTags` whole | 0x144A6B88A to 0x144A6B8AC |
| `FellowshipMakeEffectSpec` calls the ability's virtual +0x2E0 with the new spec | 0x1450E03DC |
| `CRGameplayAbility::ApplyAbilityTagsToGameplayEffectSpec`: the engine's body (`AbilityTags` +0xB0), then `AbilityInstanceTags` (+0x648) into the spec's source tags and `AbilityInstanceSetByCallerMagnitudes` (+0x668) into the spec | **0x1450D9940**; engine 0x1449D8EB0 |
| `GetAbilityInstanceTags`, `GetAbilityInstanceSetByCallerMagnitudes` exec thunks | 0x144FEDDD0, 0x144FEDD00 |
| `CRSetByCallerDamageGameplayEffect` constructor: an `AssetTagsGameplayEffectComponent` subobject with `EffectType.Magic` | 0x1450E9F70, tag at 0x1450EA0C1; heal class 0x1450EA350, 0x1450EA4A1 |

## Damage modification task and actor dependencies

Decoded against **26320967**, the damage modification task and the actor dependency effects, implemented in
`DamageModificationTasks.cs` and `ActorDependencies.cs` and written up in `docs/damage-absorption.md`:

| What | Where |
| --- | --- |
| `DamageModificationTask` factory: `IncomingDamageCharacter` +0x90, `OutgoingDamageCharacter` +0x98, `BlockOnTaskOwnerTag` +0xA0, `CapturedSourceTagsRequirements` +0xA8, `Prio` +0xF0; exec thunk 0x144EFF890, parameter names at 0x148A99660 | **0x1451115E0** |
| Task activation: handler into the incoming character's map (+0xC90) and the outgoing character's (+0xC78), keyed by `Prio` | 0x14510F960; map entry 0x145112C00, bind 0x14510D160 |
| Task handler: block tag, source tag query against context +0x330, `OnDamage` broadcast, new value from task +0xF4 | **0x145114290**; 0x1451142D1, 0x145114309, 0x14511439C, 0x1451143A9 |
| `SetDamageValue`, exec thunk 0x144F00310 | 0x145116A60 |
| Hook dispatcher: levels ascending, listeners of a level last first, virtual +0x60 | 0x1450D4920 |
| Levels of the native hooks: damage redirect 0, stagger 1, death prevention 3 | 0x1452824D1, 0x1452CA0E7, 0x1452720B1 |
| Driver delegates of the hit's target: before the attack table roll (character +0x848), after the absorption passes (+0x860); `Miss`, `Parry` and `Dodge` skip the second | 0x1450DD072, 0x1450DD3B9; `jne` 0x1450DD1D3 |
| `CRActorDependencyComponent`: instigator's class +0x28, owner's class +0x30; vtable 0x148ADF808, effect-added override at +0x2D0 | **0x1452EF3E0** |
| Its listeners: owner's class apply 0x1452F04A0 and remove 0x1452E37F0; instigator's class apply 0x1452F0820 and remove 0x1452E38D0 | lambda bodies 0x1452E9AA0, 0x1452E9B80, 0x1452E9C50, 0x1452E9D30 |
| Instigator's class apply: the hit's source is the main effect's owner (0x1452F089F), stack count of the main effect (0x1452F099F), `ApplyGameplayEffectSpecToTarget` (0x1452F0AE8) | 0x1452F0820 |
| Main effect removal: unbinds both listeners, removes the class | 0x1452EFAE0 |
| `CRGameplayEffectActorDependency` static class | 0x144FF4FE0 |

## Attribute captures

Decoded against **26320967**, the attribute captures of the calculation classes in `CalculationCaptures.cs`, written
up in `docs/attribute-captures.md`:

| What | Where |
| --- | --- |
| Capture definition, 0x40 bytes: `AttributeSource` +0x38 (`Source` 0, `Target` 1), `bSnapshot` +0x39; a statics constructor stores both as one word, 0x0100 or 0x0001 | e.g. `DamageScale` 0x1450D58ED, `DodgeChance` 0x1450D5CFF |
| Shared statics: `Strength` +0x08, `Agility` +0x50, `Intellect` +0x98, `PrimaryAttribute` +0xE0, `CritChance` +0x128, `CritMultiplier` +0x170, each `Source` with `bSnapshot` | accessor 0x1450E5720, constructor **0x1450D6E10** |
| Damage statics: 7 `Source` definitions with `bSnapshot`, 15 `Target` definitions without it | accessor 0x1450DCBE0, constructor **0x1450D5390** |
| Heal statics: `LifeSteal` +0x08, `HealThreatMultiplier` +0x128, `HealScale` +0x170, `Expertise` +0x1B8, `BalancingHealAura` +0x290 as `Source` with `bSnapshot`; `IncomingHealMultiplier` +0x50, `IncomingHealSign` +0x98, `ReflectHeal` +0xE0, `Health` +0x200, `MaxHealth` +0x248 as `Target` | accessor 0x1450E27E0, constructor **0x1450D65C0** |
| Attribute set classes of the statics: `CRBasicAttributeSet`, `CRHeroAttributeSet` (`Expertise`, `BalancingDamageAura`, `BalancingHealAura`, `Avoidance`) | 0x144F04090, 0x1450094E0 |
| `RelevantAttributesToCapture` (+0x28) additions: `CRDamageCalculationBase` 24, `CRHealCalculationBase` 12 | **0x1450D7510**, **0x1450D80C0** |
| Main stat constructors, damage: Strength, Agility, Intellect, PrimaryAttribute, UserDefined | 0x1450D8910, 0x1450D73F0, 0x1450D84C0, 0x1450D8700, 0x1450D8A30 |
| Main stat constructors, heal: Strength, Agility, Intellect, PrimaryAttribute, UserDefined | 0x1450D89A0, 0x1450D7480, 0x1450D8550, 0x1450D8790, 0x1450D8A60 |
| `CRDamageReflectDamageCalculation`, `CRLifeStealHealCalculation`, `CRReflectHealCalculation`, `CRManaGainCalculation` constructors | 0x1450D7CC0, 0x1450D85E0, 0x1450D8820, 0x1450D86D0 |
| Static class functions with the name literal, super class and constructor wrapper: Intellect damage, ManaGain, UserDefined damage, UserDefined heal | 0x144FB2320, 0x144FB2480, 0x144FB2110, 0x144FB1CF0; wrappers 0x144FB2CB0 to 0x144FB2D70 |
| `CaptureAttributeForGameplayEffect`: component 0x144A01BE0, container; `bSnapshot` test, aggregator copy (0xB8 bytes), aggregator reference | **0x144A6F7A0**; 0x144A6F7AE, 0x144AB4A30, 0x144A65E90 |
| `FGameplayEffectSpec::CaptureDataFromSource(bSkipRecaptureSourceActorTags)`: `Source` definitions at spec +0x18, 0x50 bytes each | **0x144A6F7D0** |
| Its callers: `Initialize` 0x144A80040, the periodic tick 0x144A80830, the instant execution, `SetContext` 0x144A8F240 | 0x144A801B0 (and 0x144A800CD), 0x144A808F1, 0x1449FD764, 0x144A8F27D |
| `CRBlueprintLibrary::SetEffectContext`, exec thunk 0x144F75580, the one caller of `SetContext` | 0x1452432E0 |
| `FGameplayAbilityTargetData::ApplyGameplayEffectSpec`: spec copy and context copy for each target, no capture | 0x144A4F410; 0x144A4F5B9, 0x144A4F5D8 |
| Target capture at an application; `CaptureAttributeDataFromTarget` | 0x144A6ACEB; 0x144A6F710 |
| `AttemptCalculateCapturedAttributeMagnitude`: scoped aggregator lookup, `FindCaptureSpecByDefinition`, capture evaluation | **0x144AA2990**; 0x144A9CAC0, 0x144A73C10, 0x144A6B950 |
| Aggregator evaluation and its pass over the modifiers with the parameters; `ExecuteActiveEffectsFrom` reads the target actor's tags (spec +0xE8) | 0x144AA8310, 0x144AA87B0; 0x144A72D10 |
| Attack table gather (calculation vtable +0x2E0): `CritChance`, `DodgeChance`, `ParryChance`, `BlockChance`; `min(CritChance, 1)` without `CanGrievousCrit` (preset +0x1D) | **0x1450DB760**; 0x1450DB7BD |
| Source formula's `EHitType` factor: 0.75 for `GlancingBlow` (3), `CritMultiplier` for `CriticalStrike` (4), `(CritChance - 1) x G + CritMultiplier` for `GrievousCriticalStrike` (5), 1.5 for `CrushingBlow` (6); `G` from the row of `GlobalGrievousCritScalerKey` (globals +0x368) | 0x1451079B8 to 0x1451079F9; 0x1450CDBF0 |
| Attack table roll's thresholds in `ECRAttackResult` order: miss (values +0x0C), dodge (+0x04), parry (+0x10), 0, block (+0x08), crit (+0x00), 0 | 0x14510C51D to 0x14510C5CD |
| Healing gather's `HealScale` factor of the source and target characters | 0x145362710, called at 0x1450DB9C6 |

## Absorption pool at application

Decoded against **26320967**, the pool of an absorption effect at its application, written up in
`docs/damage-absorption.md`:

| What | Where |
| --- | --- |
| `CRAbsorptionEffect` constructor: `Infinite` policy, asset tag component with `EffectType.Absorption`, `AbsorbEffectComponent` subobject | **0x1450E67B0** |
| `CRAbsorbEffectComponent`: static class (size 0x3F0), constructor, vtable | 0x144F2E4C0, **0x144F2EFF0**, 0x148ADC220 |
| Component members: `UseAbsorptionMultipliers` +0x28, `UseAscensionScaling` +0x29, `CasualPowerScaling` +0x2A, `AbsorbMagnitude` +0x30, `AbsorbConsumptionScaler` +0x210 | reflection records from 0x148ADA5A0 |
| Constructor values: both flags true (`mov word ptr [rbx+28h],101h`), `CasualPowerScaling` 0 | 0x144F2F00D, 0x144F2F01A |
| `ECRHealAndShieldScaling`: `CasterStats` 0, `FixedAmount` 1, `TargetHealth` 2 | 0x148C773D8 |
| Component `OnActiveGameplayEffectAdded` (vtable +0x2D0): removal handler bind, `AbsorbMagnitude`, `CrAddOnAbsorbValue`, consumption scaler | **0x1450BE9B0**; 0x1450BEA16, 0x1450BEA3C, 0x1450BEA67, 0x1450BEAE2 |
| Component capture definitions (vtable +0x2F8), called by `SetupAttributeCaptureDefinitions` | 0x1450BBDC0; 0x144A8FC80, call 0x144A8FE9F |
| Removal handler: pool left to the meters, entry removed | 0x1450BF430; 0x14527BB90, 0x1452E4C10 |
| `InternalOnActiveGameplayEffectAdded`, component loop; `OnStackCountChange` with no component call | **0x144A80A10**, 0x144A80A72; 0x144A86B80 |
| `ApplyGameplayEffectSpec` end: stack to `OnStackCountChange`, new effect to `InternalOnActiveGameplayEffectAdded` | 0x144A6B6B8 to 0x144A6B6E2 |
| Active effect event set: `OnEffectRemoved` +0x348, `OnStackChanged` +0x360 | bind 0x1450BEA16, broadcast 0x144A86C7F |
| `CrAddOnAbsorbValue(Handle, Value, UseAbsorbMultipliers, UseAscensionScaling, CapToOriginalValue, UpdateOriginalValue)`, exec thunk 0x144F5C810 | **0x14521BE40** |
| Its ascension term: tag `HeroModifier.ReduceHealingAndAbsorb` (global 0x14A3CA520) among the instigator's owned tags (component +0x1028), `IsInStronghold` 0x14523D200, row getter of `GlobalAscensionReduceAbsorptionScalerKey` (globals +0x360) | 0x14521BF64 to 0x14521BFD8; 0x1450CDB10 |
| Healing's condition for the row of `GlobalAscensionReduceHealingScalerKey` | 0x145244280 |
| `IncomingAbsorptionMultiplier` +0x288, `OutgoingAbsorptionMultiplier` +0x298 of `CRBasicAttributeSet`, constructor value 1 | getters 0x1452EC3E0, 0x1452ECAD0; stores 0x1450BBA88, 0x1450BBAA3 |
| `Expertise` +0x58, `CasualDamageScaling` +0x238, `CasualHealthScaling` +0x248 of `CRHeroAttributeSet` | 0x145310E20; records 0x148C0EFC0, 0x148C0F740, 0x148C0F780 |
| `SetByCaller.System.EffectOriginalAbsorption` tag global; cap and write in `CrAddOnAbsorbValue` | 0x14A3CA678; 0x14521C0B5, 0x14521C0E1 |
| Effect's `CRAbsorbEffectComponent` lookup, `CasualPowerScaling` read | 0x145210FA0, 0x14521C05D |
| Power scale of a heal or an absorb: per character `MaxHealth / CasualHealthScaling / BaseHealth` | **0x145362710**, 0x1453625E0 |
| `CRGameStateBase`: vtable 0x148BF2B28, `CurrentDungeonDifficulty` +0x458, `DungeonGameMode` +0x45C, `PowerScalingConfig` +0x4E0, `IsPowerScalingActive` (vtable +0x848) false | 0x1411A3840; config lookup 0x1453533F0 |
| `CRGameStateDungeon` vtable 0x148BF6488, `IsPowerScalingActive`; profile's `HighestDungeonDifficultyToScaleAt` (+0x30) test | **0x1453543D0**, 0x1453632C0 |
| `EDungeonGameMode`: `Unknown` 0, `Contract` 1, `QuickPlay` 2, `Zone` 3, `Pinnacle` 4, `Casual` 5 | 0x148BEFC30 |
| `CRPowerScalingSettings` static class, profile by game mode | 0x14504B680, 0x145372F10 |
| `CRCharacterBase` natives `AuthRemoveAbsorptionByHandle`, `AuthUpdateAbsorption` (exec thunks) | 0x144F871D0, 0x144F87260 |
| `CrGetRemainingAbsorbValue`, exec thunk 0x144F61430 | 0x145222400 |
| `ApplyExternalEffectSpec`, exec thunk 0x144F59CE0 | 0x145216BF0 |
| SetByCaller magnitude of an active effect by handle: write (component vtable +0x6E8), read | 0x145243230, 0x145232130 |
| Absorption pass's consumption scaler read from the active effect's spec, default 1 | 0x1450E4E3F, 0x1450E4DB0 |
