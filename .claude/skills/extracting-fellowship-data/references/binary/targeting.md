# Binary addresses: targeting and multi-target falloff

## Multi-target falloff

Decoded against **25647984**, implemented in `TargetCountFalloffs.cs` and the
`MultiTargetDamageFalloff` text in `Settings.cs`:

| What | Where |
| --- | --- |
| `CRBlueprintLibrary::CalculateMultiTargetDamageFalloffScaler` | **0x145200A70**, exec thunk 0x144F4E560 named by the ASCII literal at 0x148ADC388 |
| `CalculateAndSetMultiTargetDamageFalloffScaler`, writes the scaler as a SetByCaller magnitude | **0x145200540**, exec thunk 0x144F4E030 |
| `T = clamp(trunc(threshold), 0, INT_MAX)` | `cvttss2si` at 0x145200A99, clamps at 0x145200AA4 and 0x145200AAB |
| `sqrt(T / N)` when `N > T` | `cmp` at 0x145200AAE, `divss` at 0x145200AC0, `sqrtss` at 0x145200AC7 |
| 1.0 otherwise, and for an invalid threshold or `N ≤ 0` | 0x145200AD6 loads 1.0 from 0x147BC0010 |
| Target selection `MinNumberOfTargets` +0x28, `MaxNumberOfTargets` +0x50, both `FScalableFloat` | records 0x148C59220 and 0x148C59260 |
| Both default to literal 1.0 on every ActorSet-family constructor | e.g. RandomActorSet 0x14505DA60, Max store at 0x14505DA9D |
| The cap applied to the candidate list | 0x1450EFF30, vtable slot +0x2C8, subset picker at 0x1450F0158 |
| `CalculateAndSetMultiTargetDamageFalloffScalerInt`, the target count passed as an int | **0x145200740**, exec thunk 0x144F4E300 named by the ASCII literal at 0x148ADBD30 |
| Int form: the same `T` clamp and `sqrt(T / N)` | `cvttss2si` at 0x1452007C5, `cmp ebp,eax` at 0x1452007DB, `sqrtss` at 0x1452007F4 |
| Int form: `N ≤ 0`, a null tag or an invalid spec writes no magnitude at all | `test ebp,ebp` / `jle` at 0x145200787 jumps to 0x145200815, past the SetByCaller write at 0x145200808 |

The threshold argument is parameter 1 of all three natives and is an `FScalableFloat` instance
variable. The call is not always on the ability's own graph. `TargetCountFalloffs` reaches it three
ways:

| Route | Example | Where the threshold is |
| --- | --- | --- |
| The ability's own package | `GA_Gunde_AoeDamageAndStun` | the ability's property |
| An actor the ability spawns through `BeginSpawningActor` | `BP_Sune_DroppedPulseAoe_AoeActor` from `GA_Sune_DroppedPulseAoe` | the ability's property when it calls `SetStructurePropertyByName` on the spawned actor with that property name before `FinishSpawningActor`, otherwise the actor's own default |
| A component the ability looks up through `Actor:GetComponentByClass`, and the actor that component spawns through `CRSpawnActorLibrary:BeginDeferredActorSpawn` | `GA_Mosse_Passive_ExplosiveMinions_Activation` → `AC_Mosse_ExplosiveMinionHandler` → `BP_Mosse_ExplosiveMinion` | the actor's own default, `Mosse.ExplosiveMinion.TargetCountDamageScalingThreshold` = 8 |
| An ability granted by an effect the ability applies, through `AbilitiesGameplayEffectComponent.GrantAbilityConfigs` | Coalescing Frost: `CAA_Talent_Rime_Chillblain` grants `GA_Rime_Passive_ChanneledBeamSingleDamageMonitor`, which applies `GE_Rime_Talent_CleaveBuildUpPerTick_VisualBuff`, which grants `GA_Rime_Talent_Passive_ChanneledBeamSingleDamage_DelayedAoe_BuffMonitor`; its call at ubergraph offset 1565 reads `Rime.ChanneledBeamSingleDamage.Talent.DelayedAoe.TargetCountThreshold` = 5 | the granted ability's property |

Each hop follows only the statements a character holding no tags reaches. `BareStateWalk.Boolean`
evaluates each branch condition with every tag test false, and a branch that evaluates false gates
the statements only it reaches. A boolean member set to true only inside such a branch, and false
everywhere else, reads as false. In a spawned actor or a granted ability the same gate applies to the
falloff calls themselves. An effect counts as applied only as an argument of a spec maker or an
`ApplyGameplayEffect` call; `RemoveActiveGameplayEffectBySourceEffect` does not apply one.

| Not followed | Why |
| --- | --- |
| Cold Snap → Glacial Assault stacker, threshold 12 | `GA_Rime_InstantSingleDamage` applies the stacker under `HasMatchingGameplayTag(TalentInstantAndBonusDamageTag)` at offset 1433 |
| Entropy's Claim → `GA_Lisa_Passive_Talent_SingleTargetDot_DotAoe`, threshold 5 | the base dot grants it, but its graph runs only while `Has Talent`, set true only under a tag test at offset 1387 |
| Serenity → `GA_Meiko_Talent_Passive_InstantSelfDefensive_DamageReductionLessHeal_AoeDamage`, threshold 5 | the ungated reference at offset 2010 is a removal; the application at 2173 is under `Talents.Meiko.InstantSelfDefensive.DamageReductionLessHeal` |
| `BP_Firemage_FireToad` | `AC_Firemage_FrogTracker` spawns it under `HasMatchingGameplayTag(Talent_BonusFireToad_Tag)`, and abilities reach the tracker only through the function library `BPFL_FiremageUtils` |

The effect a scaler is tied to is the class argument of the spec maker feeding the call's spec
parameter. Its position differs by maker: parameter 0 of `FellowshipMakeEffectSpec`,
`MakeOutgoingGameplayEffectSpec` and `FellowshipMakeEffectSpecBasedOnOtherEffectSpecContext`,
parameter 1 of `FellowshipMakeLooseEffectSpec` and `FellowshipMakeEffectSpecAsIfByOriginalAbility`.
The extractor takes the first parameter naming a `GameplayEffect` tag.

`DT_AbilityData_AdvancedLogs_AbilityData` names the Coalescing Frost buff monitor "Soulfrost Torrent"
under that ability's own row key, while its description is Coalescing Frost's. The ability export has
that name as the game has it.

## Target selection defaults

Decoded against **26320967**, the target selection defaults in `CreatureAbilityReads.cs`:

| What | Where |
| --- | --- |
| ActorSet `MinNumberOfTargets` +0x28, `MaxNumberOfTargets` +0x50: `Value` 1.0, no curve row, in every subclass | ActorSet 0x14506EE80 (stores 0x14506EEA9, 0x14506EEC7); RandomActorSet **0x14506F0F0** (0x14506F10B, 0x14506F12D) |
| Threat `SelectionType` +0x50: 0, `ThreatSorted`, the allocation's zero fill; `NumberOfTargets` +0x28 1.0 | constructor 0x14506F350 stores nothing past +0x48; 1.0 at 0x14506F379 |
| RemainingHealthActorSet `SelectionType` +0x78: 0, `LeastHealthLeft` | constructor 0x14506F2E0, store 0x14506F341 |
| RandomPreferRoleActorSet `PreferredRole` +0x78: 0, `ROLE_TANK` | constructor 0x14506F160, store 0x14506F1C1 |
| A class's constructor: name literal, registration record [-8] StaticClass, `GetPrivateStaticClassBody` argument [r11-30h] | 0x14144CE70; UObject base constructor 0x14156D290 |

## Hero threat targeting

Decoded against **26320967**, the hero threat target acquisition, the targeting filters and the aggro subsystem,
written up in `docs/hero-threat-targeting-spirit-and-resource-lines.md`:

| What | Where |
| --- | --- |
| `AcquireTargets_HeroThreat(TargetingCharacter, SelectionPolicy, FilterCollection)`, exec thunk 0x145072740 | **0x1450FB130** |
| `CRAggroSubsystem`: static class (size 0xE8), vtable, getter from an object's world; map owner to targets +0x48, map target to owners +0x98 | 0x144F326E0, 0x148AE20D0, 0x1452C6DE0 |
| Lookup in the target to owners map; relation adder `(subsystem, owner, target)` | 0x1452C7840; **0x1452C25A0** |
| Relation removers: a character's, an owner's, a component's | 0x1452C5500, 0x1452C5870, 0x1452CE280 |
| `CRAggroComponent` (AI character +0xDB8): threat list +0x138 (entry 0x10: target, threat +8, time +0xC), threat add, additive wrapper, threat getter | **0x145143870**, 0x145141AA0, 0x145140FD0 |
| Threat add's tests: hostility table, `CharacterStatus.PauseSuccessiveThreatGeneration` (0x14A3CA228), relation adder call | 0x148D2CB40, 0x1451439FF, 0x145143AC1 |
| Applied effect threat handler, bound by the base character's `PossessedBy` to component +0x1A0 and +0x170 | **0x1452EFFC0**; 0x1452F1675, 0x1452F16B7 |
| Its tags: `EffectLogic.NoThreatGeneration`, `EffectType.Beneficial`, `EffectType.Harmful`, `Effect.Buff`, `Effect.Debuff` | 0x14A3C9E98, 0x14A3C9E68, 0x14A3C9E70, 0x14A3C8D20, 0x14A3C8D30 |
| Threat to nearby AI characters; `CharacterStatus.DoNotReceiveThreadPropagation` | 0x14513CCD0; 0x14A3CA230 |
| Threat execution (set-by-caller tag global 0x14A3CA5D0); threat multiplier execution (`SetByCaller.ThreatMultiplier` 0x14A3CA5D8); an execution over the same map with the tag global 0x14A3CA5E0 | 0x145108410; 0x145109880; 0x145109DA0 |
| Base character's revive routine; hero override (vtable +0xA68) | 0x1452E4C20; 0x14530B180 |
| Filter context (0x48): character +0, location +0x10, direction +0x28, transform flag +0x40; constructor with a transform; origin getter | 0x1450F4140; **0x1450CE450** |
| Filter collection application with pruning, without | 0x1450CC200, 0x1450CC130 |
| `AddFilter_Distance` exec thunk, filter vtable, apply, one target's test, distance to a character's collision | 0x1450668C0, 0x148CA84C0, 0x1450FE100, 0x1450F4B50, **0x145239ED0** |
| `AddFilter_LineOfSight` exec thunk, filter vtable, apply; `CRSightSubsystem` class, character test, location test | 0x145067D80, 0x148CA85B0, 0x1450FF250; 0x14505A360, 0x1452C45C0, 0x1452C4FF0 |
| `AddFilter_CharacterContext` exec thunk, parameter records, filter vtable, one target's test | 0x1450660E0, 0x148CA51D0, 0x148CA8510, **0x1450F49C0** |
| State getters: dead, in combat, untargetable, untargetable for a team, unhittable, falling, moving | 0x1452EB520, 0x1452EB660, 0x1452EEAE0, 0x1452EEC10, 0x1452EBB40, 0x1452EB5C0, 0x1452EB700 |
| `Status.Untargetable`, `CharacterStatus.Untargetable`, `CharacterStatus.Unhittable` tag globals | 0x14A3CA9F8, 0x14A3CA190, 0x14A3CA198 |
| `ECRTargetFilter_BoolState` record, members | 0x149F90838, 0x148AD8070 |
| `CRAbilityTargetSelectionPolicy_ClosestActorSet`: class registration, vtable, `ActorSet` rule (+0x2C8), least distance picker (+0x2D0) | 0x14506C5C0, 0x148CB5B48, 0x145105040, **0x145103070** |
| `CrApplyTransformTargetingFilters`, exec thunk 0x145069000, parameter records 0x148CA2200 | **0x14524B910** |
| Native function table of the targeting library (name, exec thunk) | 0x148CA87E0 onward |
