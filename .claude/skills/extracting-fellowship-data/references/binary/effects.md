# Binary addresses: gameplay effects

## Periods, refresh and partial ticks

Decoded against **26320967**, written up in `docs/effect-periods.md`:

| What | Where |
| --- | --- |
| `FActiveGameplayEffectsContainer::ApplyGameplayEffectSpec` | **0x144A6A660** |
| Stack refresh: `ExistingStackableGE->Spec = Spec`, existing effect returned | assignment 0x144A66DD0 called at 0x144A6A93B; `mov rax,r12` 0x144A6B6F4 |
| `bSetDuration` from Def +0xA11, `bSetPeriod` from Def +0xA12 | 0x144A6A99D, 0x144A6A9A9 |
| `CRAbilitySystemComponent` vtable 0x148AB98B8: partial tick +0x948, period +0x950, refresh duration +0x958, time rate +0x960 | 0x1452D4B70, 0x1452D5C70, 0x1452D7CD0, 0x1452D5EF0 |
| Period: `/ Haste` of the instigator, `x SetByCaller.System.TickRateOverride` | `divss` 0x1452D5E0B, `mulss` 0x1452D5E3A; tag global 0x14A3CA658 |
| `EffectLogic.TickrateNotAffectedByHaste`, `EffectLogic.TickrateNotAffectedByHasteExclusively` | tag globals 0x14A3C9EA0, 0x14A3C9EA8 |
| `GetGameplayEffectCustomTickPeriodScaler`, `SetGameplayEffectCustomTickPeriodScaler` | 0x1452365A0, 0x145243620; exec thunks 0x144F6CA60, 0x144F75930 |
| Applied `EffectType.Dot` and `EffectType.Hot` effects kept at component +0x13B0 | 0x1452D8D70, tag globals 0x14A3C9E20, 0x14A3C9E28 |
| Haste change delegate, loop over the kept handles, timer refresh, timer rated again | 0x1452EFC60, 0x1452F2830, 0x1452F2A70, 0x1452DC7E0 |
| Refresh duration: `+ clamp(D x CarryOverLimit, 0, remaining)`, globals +0x334 | `mulss` 0x1452D7E11 to `addss` 0x1452D7E22; tags 0x14A3C9F18 `EffectLogic.CarryOverDuration`, 0x14A3C9F20 `EffectLogic.Proc` |
| `FActiveGameplayEffectsContainer::CheckDuration`, partial tick call | **0x144A6FAB0**, call 0x144A6FD3A |
| Partial tick: `SetByCaller.PartialTickFactor` = elapsed / rate, `MinimumPartialTickTime` at globals +0x32C | `divss` 0x1452D4D26, `comiss` 0x1452D4D13; tags 0x14A3CA5F0, 0x14A3C9F10 `EffectLogic.IgnorePartialTicks` |
| Ability system globals through the `GameplayAbilities` module, vtable +0x40 | 0x1450BD610 |
| `CRDamageCalculationBase` driver, attribute gather, source formula, target formula | 0x1450DCF40, 0x1450DB100, **0x1451079A0**, 0x145107A70 |
| Source formula: `x (Expertise + 1)`, `x PartialTickFactor`, `x StackCount`, `x BalancingDamageAura`, round | 0x145107A30, 0x145107A3D, 0x145107A48, 0x145107A53, 0x1412A7850 |
| Damage capture statics: `DamageScale` +0x50, `DifficultyDamageScale` +0x320, `Expertise` +0x560, `BalancingDamageAura` +0x5F0 | accessor 0x1450DCBE0, constructor 0x1450D5390 |
| Calculation preset row flags: `CanBeBlocked` +0x1B to `ApplyAscensionScaling` +0x30 | bit setters of the reflection records at 0x148ABADE0 onward |
| Healing gather; ascension scale from `GlobalAscensionReduceHealingScalerKey` (globals +0x358) | 0x1450DB8C0, flag test 0x1450DBB73, getter 0x1450CDB20 |

## CrAddToAndRecalculatePeriodicEffect

Decoded against **26320967**, `CrAddToAndRecalculatePeriodicEffect` in `docs/effect-periods.md`:

| What | Where |
| --- | --- |
| Name literal, native table entry, exec thunk | 0x148B13660, 0x148B30CC0, 0x144F5CA10 |
| Body; `TargetingFilters` check; return value false on every path | **0x14521C1D0**; 0x14524B830 called at 0x14521C2B1; 0x14521CB2F |
| Query: `EffectSource` +0x178 = `Source`, `EffectDefinition` +0x180 = `EffectClass`, on `Target`'s component; first live handle | stores 0x14521C349, 0x14521C365; `GetActiveEffects` 0x144A0D680; loop 0x14521C410 |
| `FGameplayEffectQuery::Matches(Spec)`: context vtable +0x58 (`GetSourceObject`, as the `EffectContextGetSourceObject` thunk 0x144A32A60 calls it) against `EffectSource`; `Def` against the class default object | 0x144A82E23 to 0x144A82E4C; 0x144A82E57 to 0x144A82EBC |
| Fresh: `AddedValue / (floor(D/P) + Fmod(D,P)/P + bExecutePeriodicEffectOnApplication)`, spec `Duration` +0x50, `Period` +0x54, CDO +0x240 | 0x14521C992 to 0x14521C9DF; getters 0x144A78C20, 0x144A7B020; bit setter 0x1434A2410 |
| Existing: time remaining `D - D x ((t - start +0x2EC) x rate +0x2DC / D + offset +0x2E0)` | 0x144A7BF10 |
| Existing: period timer (+0x318) remaining and elapsed | 0x1452D5AC0 (`GetTimerRemaining` 0x144042D40), 0x1452D5A10 (`GetTimerElapsed` 0x144042CD0) |
| Existing: ticks left `ceil(clamp(R-Pr,0,10000)/P) + f + [f==0]`, `f` from `Fmod(R-Pr,P)` or `Pe+R` | 0x14521C6B4 to 0x14521C732; 10000 at 0x147C084C8; `Fmod` 0x1411EA290 |
| Existing: new tick `(left x V + AddedValue) / (floor(D/P) + Fmod(D-Pr,P)/P)` | 0x14521C737 to 0x14521C782; `V` 0x145232130; `D` 0x144A0EF40 |
| Duration restart: vtable +0x740 `ModifyActiveEffectStartTime(D - R)`, start `+= diff / max(rate, 0.0001)`, then `CheckDuration` | 0x14521C83F; 0x144A83160, `CheckDuration` call 0x144A83236 |
| Magnitude edit: vtable +0x6E8 `UpdateActiveGameplayEffectSetByCallerMagnitude` | 0x14521C874; 0x144A911F0, `SetSetByCallerMagnitude` 0x144A8FB20 |

## Applied-effect listeners

Decoded against **26320967**, the applied-effect listeners in `docs/effect-periods.md`:

| What | Where |
| --- | --- |
| `UAbilitySystemComponent::ApplyGameplayEffectSpecToSelf`: handle and `&AppliedEffect->Spec` after the apply | call 0x1449FD5AC, `lea r12,[rax+18h]` 0x1449FD5CA |
| Broadcasts with that live spec: `OnGameplayEffectAppliedDelegateToSelf` (component +0x170), then the instigator's `OnGameplayEffectAppliedDelegateToTarget` (+0x188) | 0x1449FD821, 0x1449FD83B |
| Delegate broadcast, last listener first | **0x144A00010**, `sub rsi,1` / `jns` 0x144A0008D |
| `AddUObject`, new listener at the end of the invocation list | 0x1449EDE80 |
| `UAbilityTask_WaitGameplayEffectApplied_Target::RegisterDelegate` | 0x144A1FAD0 |
| `UAbilityTask_WaitGameplayEffectApplied::OnApplyGameplayEffectCallback`: tag requirements, `Locked` (task +0x240), `new FGameplayEffectSpec(SpecApplied)` | **0x144A176A0**, copy at 0x144A177CE |
| `FGameplayEffectSpec` copy constructor, size 0x298 | 0x144A62750 |
| `FGameplayAbilityTargetData::ApplyGameplayEffectSpec`, a spec copy for each target | 0x144A4F410 |

## Duration policy

Decoded against **26320967**, implemented in `DurationPolicies.cs` and written up in `docs/effect-periods.md`:

| What | Where |
| --- | --- |
| `UGameplayEffect` constructor stores `DurationPolicy` (+0x30) 0, `Instant` | 0x144A63AB0, store 0x144A63ED7 |
| `CRGameplayEffectDamage` constructor, no store at +0x30; class registration 0x144FF3E90, constructor wrapper 0x144FF5590 | **0x1450E84D0** |
| The other native effect classes' registrations, each with its name literal and its constructor wrapper | 0x144FF4380 to 0x144FF5090, wrappers 0x144FF5500 to 0x144FF5650 |
| Their constructors, each with one store at +0x30 after the `UGameplayEffect` constructor call | 0x1450E67B0 to 0x1450EA350, the table in `docs/effect-periods.md` |

## Stacks

Decoded against **26320967**, the effect stack rule in `EffectStacks.cs`, written up in `docs/effect-stacks.md`:

| What | Where |
| --- | --- |
| Stack lookup: none for `StackingType` (+0x9E1) 0 or the `Instant` policy; `AggregateBySource` matches the instigator component | **0x144A74BD0**; 0x144A74BFD, 0x144A74C0F, 0x144A74DC7 |
| Stack count `min(existing + applied, StackCountMax)`: spec `StackCount` +0x1C0, spec `StackCountMax` +0x58 | 0x144A6A78F to 0x144A6A7AD, 0x144A6A977 to 0x144A6A98B |
| Spec `StackCountMax` from the effect's `StackCountMax` scalable float (+0x9E8), rounded. `StackLimitCount` (+0x9E4) has no reader | 0x144A8F520 to 0x144A8F550 |
| Overflow routine: `OverflowEffects` +0x2B0, `bDenyOverflowApplication` +0x2C0, `bClearStackOnOverflow` +0x2C1 | **0x144A7C3F0**, called at 0x144A6A782 |
| Period timer set again under `StackPeriodResetPolicy`; next-frame tick for `bExecutePeriodicEffectOnApplication` (+0x240) | 0x144A6B2F4 to 0x144A6B518, flag test 0x144A6B3BB |
| `StackExpirationPolicy` (+0xA13) at the end of the duration | 0x144A6FC35 |
| `UGameplayEffect` constructor stores at `StackingType`, `RecaptureSourceAttributesBeforeEveryExecution` (+0xA10), the duration and period policies | 0x144A63EEE, 0x144A63E60, 0x144A63F2B |
| `CRChargeEffect` constructor stack stores: `AggregateByTarget`, `NeverRefresh` and `NeverReset`, `RemoveSingleStackAndRefreshDuration`, `StackCountMax` 0. No other routine stores at +0x9E1 or +0xA13 | 0x1450E71E0; 0x1450E749D, 0x1450E74D3, 0x1450E74DC, 0x1450E74CA |
| `GetStackCount`; the damage gather's read and its `bSilentStack` clamp (bit 0 of +0xA98, setter 0x144FF4170) | 0x144A7BDD0; 0x1450DB595, 0x1450DB5BE |
| Healing driver's stack count read; healing formula's multiply | 0x1450DE6AA; 0x145107770, `mulss` 0x145107874 |
| `RecaptureSourceAttributesBeforeEveryExecution`: source capture again before a tick and before an instant execution | 0x144A808C4, 0x1449FD735; capture 0x144A6F7D0 |
| `FellowshipMakeLooseEffectSpec`, exec thunk 0x144F66590: `MakeOutgoingSpec` on the source's component, 8th argument the level, 9th to `SetStackCount` | **0x14522E110**; 0x14522E22E, 0x14522E249 |
| `CalculateAndSetMultiTargetDamageFalloffScaler` in this build, exec thunk 0x144F5AD60; actor count from `GetAllActorsFromTargetData` 0x144A0D930 | **0x145218380**, `sqrtss` 0x1452184C1 |
| `AcquireTargets_CylinderAoe`, exec thunk 0x145072420; character query, flat list walk | **0x1450FAD20**; 0x1450F3920, 0x145534620 |
| `CRGameplayEffectDamage` static class | 0x144FF3E90 |

## Visual delay of a spec

Decoded against **26320967**, the visual delay of a spec, written up in `docs/effect-stacks.md`:

| What | Where |
| --- | --- |
| `FellowshipMakeEffectSpec(EffectClass, VisualDelay, ScaleVisualDelayWithAbilitySpeed, Level, StackCount)`: `MakeOutgoingSpec`, `SetStackCount`, visual delay | 0x1450E0230; 0x1450E02F5, 0x1450E0332, 0x1450E0391 |
| Visual delay on a spec: `/ ability time factor` under the scale flag | 0x145244120, `divss` 0x14524416C |
| `ServerVisualizationTime` (`CRGameplayEffectContext` +0x80) = world time (world vtable +0x730) + delay | **0x14522CFC0**, store 0x14522D00E |
| Context members: `CachedInstigatorLifeIndex` +0x84, `EffectContextID` +0x88, `AbilityActivationID` +0x90, `RootGEDef` +0x98 | records from 0x148BE9728 |
| `UCRGameplayCueManager`: static class, vtable, cue handling (+0x318), tick over the kept cues | 0x144FF1B20, 0x148BE9150, **0x1450EDB70**, 0x1450F22D0 |
| Kept `Executed` cues: list at manager +0x2C8, element 0xF0, time +0xEC; engine handling | 0x1450EDC07 to 0x1450EDDC7; 0x144A7D3A0 |
| Health change routine: Health set, then the event with `VisualizationWorldTime` (+0x80) from the context | 0x1450C4E72, 0x1450C4F70 |
| Health change event members: `OverHealOrOverKillAmount` +0x6C, `VisualizationWorldTime` +0x80, `TargetHealthPercent` +0x84 | records 0x148AAED90, 0x148AAEDD0 |
| `GetVisualDelayFromEffectContext`, `GetVisualDelayFromEffectSpec`, `GetRemainingActiveEffectVisualDelay` | 0x14523A170, 0x14523A1D0, 0x145239890 |
| `CRAbilitySystemComponent::ApplyGameplayEffectSpecToSelf`: `Status.Stasis` test, chance to apply, engine calls | 0x1452D0F50; 0x1452D1042, 0x1452D14C3, 0x1452D156A, 0x1452D159A |
| Log record time: `FDateTime` clock to Unix seconds (+0) and milliseconds (+8) | **0x145277950**, clock 0x14130C1A0 |
| Damage writer: record constructor, then the time | 0x145297249, 0x145297252 |
| Line writer's time text, `%Y-%m-%dT%H:%M:%S` | 0x145284D30, literal 0x148D350C8 |

## Linked effects

Decoded against **26320967**, `CRLinkedEffectComponent`, written up in `docs/commit-links-possession-events.md`:

| What | Where |
| --- | --- |
| Static class body (size 0x40), constructor, vtable; one override, `OnActiveGameplayEffectAdded` (+0x2D0) | 0x14502F880, **0x145030020**, 0x148C495C0; **0x1450BEF10** |
| Constructor values: `ShouldChildrenRemoveLinkedOnDestroy` +0x28 and `ShouldParentRemoveLinkedOnDestroy` +0x29 true, `ShouldChildrenUpdateLinkedStackCount` +0x2A and `ShouldParentUpdateLinkedStackCount` +0x2B false | `mov dword ptr [rbx+28h],101h` 0x14503003D; records 0x148C46E40 to 0x148C46F00 |
| `AdditionalEffectsToApply` +0x30, entry 0x70: `EffectClass` +0x00, `RequiredSourceTags` +0x08, `ApplyTo` +0x28, `RequiredTargetTags` +0x30, `BannedSourceTags` +0x50 | records 0x148C46F40, 0x148C46F80 |
| Entry's tag test against the parent spec's `CapturedSourceTags` (+0x60) and `CapturedTargetTags` (+0xE8) | 0x1450EB070, called at 0x1450BF0EA |
| Authority test (container +0x118), linked spec from the parent's spec, apply (+0x6B0) | 0x1450BEF28, 0x144A802C0, 0x1450BF316 |
| Handles kept on the effect context (+0xA0, count +0xA8) | 0x1450BF01E, 0x1450BF329 |
| Removal handler on `OnEffectRemoved` of the parent (flag test 0x1450BEFAD) and of each linked effect (0x1450BF374): `RemoveActiveGameplayEffect(handle, 1)` on every handle | **0x1450BF520**, call 0x1450BF5DE |
| Stack handler on `OnStackChanged` under the two stack flags | 0x1450C3CB0; tests 0x1450BEFFC, 0x1450BF3A3 |
| `GameplayEffectComponent` vtable and constructor | 0x1489478B8, 0x144AA0090 |

## Lowest value index and delayed effect application

Decoded against **26320967**, the lowest value index, the outgoing effect cache and the delayed effect application,
written up in `docs/butterfly-tie-order-delayed-effects-and-spirit-point-grants.md`:

| What | Where |
| --- | --- |
| `CRBlueprintLibrary::CrGetLowestValueIndex(TArray<float>)`, exec thunk 0x144F60C30, native table entry 0x148B30F10 | **0x1452213B0** |
| Its compare: `best` from `FLT_MAX` (0x147CCE8D8), index from -1, a strictly lower value alone replaces | `comiss` 0x145221480, `cmovbe` 0x145221489; four-element loop 0x1452213F0 |
| `CROutgoingEffectCacheComponent`: class registration (size 0xC0), constructor, vtable; handle array +0xA8, delegate handle +0xB8 | 0x14503DCA0, 0x145270960, 0x148C60900 |
| Its natives `GetAllActiveEffectsOfType`, `GetAllActiveEffectsWithAssetTags`, `GetOutgoingEffects`: exec thunks, native table | 0x14503EFF0, 0x14503F100, 0x14503F320; 0x148C60DF8 |
| `GetAllActiveEffectsWithAssetTags` body: `EffectTagQuery` (query +0x68), walk of the array from index 0 | **0x145279850**; 0x145279960, 0x145279B6D to 0x145279BE7 |
| `GetAllActiveEffectsOfType` body | 0x145279770 |
| Cache `BeginPlay` (vtable +0x3C0): binding to the owner component's `OnGameplayEffectAppliedDelegateToTarget` (+0x188), first fill | **0x145272100**; 0x145272185, 0x14521FE50 |
| Cache applied handler: `AddUnique` at the end, removal delegate (event set +0x18) bound | **0x14527DBD0**; 0x145261BC0, 0x14527DC7E |
| Cache removal handler, entries after the removed one moved down in order; unbind (vtable +0x478) | 0x14527DCA0; 0x14527DB30 |
| Event set of an active effect by handle; character's ability system component getter | 0x144A0D650; 0x1452EBDE0 |
| `CRAbilitySystemComponent::DelayEffectApplication(Spec, TargetData, Delay)`, exec thunk 0x144F17220, native table entry 0x148ABA460 | **0x1452D3950** |
| Its authority test, pending map (component +0x1400, entry 0x50, timer handle +0x40), id counter | 0x1452D396D to 0x1452D39AE; 0x1452D3A1B; 0x14A3C845C |
| Its timer: world timer manager, rate `Delay`, loop false, first delay -1 | 0x1452D3B23, 0x1452D3C09 to 0x1452D3C2E |
| Timer handler: entry removed, spec applied to each target of the target data | **0x1452D8B80**; 0x1452D8C1E, 0x145216BF0 called at 0x1452D8C3A |
| `UWorld::GetTimerManager` | 0x1440B8620 |
