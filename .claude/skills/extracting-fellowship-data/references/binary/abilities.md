# Binary addresses: abilities

## Asset tags and scalable floats of an ability cost

Decoded against **25647984**, implemented in `BareStateWalk.cs` for `GMMC_Lisa_ResourceManager`, the
Chrona cost:

| What | Where |
| --- | --- |
| `GetAllAssetTagsForThisEffect`: spec `DynamicAssetTags` (+0x190) plus the Def's AssetTags-component `CombinedTags` at GE+0xA28 | **0x14521A620**, exec thunk 0x144F5B990; append at 0x144A6BBEA/0x144A6BBF7; GE+0xA28 writer 0x144AA4B90 at vtable +0x2F0 |
| `GetGameplayEffectDef`: the Def's **class**, not its CDO | **0x14521E060**, exec thunk 0x144F5F7C0; `ClassPrivate` read 0x141229340 |
| `GetCapturedAttribute`: the captured attribute's evaluated current value | **0x14521B530**, exec thunk 0x144F5C740; capture lookup 0x144A68940, aggregator evaluate 0x144A9D040 |
| `GetScalableFloat64Value`: `Value × row` at level 0 | **0x1452214C0**, exec thunk 0x144F61EE0; `mulss` at 0x144A9D37A |

## Procs per minute

Decoded against **26320967**, implemented in `ProcRolls.cs` and the `ProcPerMinuteRoll` text in
`Settings.cs`, written up in `docs/proc-rolls.md`:

| What | Where |
| --- | --- |
| `execRollProcPerMinute`, in `CRRandomStreamComponent`'s native table beside `ControlledRandomBool` | **0x145055FF0**, table entry 0x148C86F08, name literal 0x148C856E0 |
| `CRRandomStreamComponent::RollProcPerMinute(FGameplayTag ProcTag, float RealProcsPerMinute, bool ScaleWithHaste)` | **0x1452CBD20** |
| Hasted rate: `rate × Haste`, the owner's `Haste` attribute found by name | `mulss xmm0,xmm8` at 0x1452CBF87, FName at 0x1452CC0DA |
| Base chance `rate × max(0, t) ÷ 60`, drought factor `max(1, 0.05 × rate × min(d, 1000) − 3.5)` | 0x1452CBFD1 to 0x1452CC00B |
| First-proc floor `rate ÷ max(FirstProcChanceFloorPPMDivisor, 0.1)` | 0x1452CC049 to 0x1452CC069; divisor at component +0x14D8, default 8.0 stored by the constructor at 0x1452C220F |
| The roll: `(rand() & 0x7FFF) ÷ 32767`, proc when the chance exceeds it | 0x1452CC011 to 0x1452CC083 |
| Per-stream state keyed by `ProcTag`: last roll time +0, last proc time +4, procced flag +8 | map at component +0xF8, element stride 0x1C |

The Blueprint side is the rate expression: Dragonbone Dice passes `PPM × (CritChance + 1)` with
`ScaleWithHaste` false; 21 of the build's 25 calls pass true and the row alone.

## Cooldown recovery

Decoded against **26320967**, behind the Cooldown Recovery values in `CommitTriggers.cs`,
`EffectModifiers.DurationScalingOf` and `MagnitudeCalculations.Formula`:

| What | Where |
| --- | --- |
| `WeaponAbilityCooldown` base writer, sets 0 and then the weapon ability's cooldown | **0x14537A060** |
| Scalable float at ability +0x448, evaluated at ability level | **0x1450E1D40** |
| `WeaponAbilityCooldown` attribute getter, field +0x208 | **0x145375400** |
| `AbilityType.Weapon` tag global, literal 0x148D443C0 | **0x14A3CA048** |
| `GetGameplayEffectStackCount`, exec thunk 0x144F6CFD0 | **0x1452369C0** |
| `AuthRegisterAbilityTimeWithEffectForOwningAbility`, exec thunk 0x144F2DFB0 | **0x1452593A0** |

## Cooldowns

Decoded against **26320967**, implemented in `AbilityCooldowns.cs` and written up in
`docs/cooldown-haste.md`:

| What | Where |
| --- | --- |
| `UCRGameplayAbility` constructor; `CooldownDuration` +0x448 `Value` 0, no table, row or registry | **0x1450D7D60**, stores 0x1450D7E1E to 0x1450D7E46 |
| `FScalableFloat` evaluator, shared by `IsValid` 0x144AACDD0 and `GetValueAtLevel` 0x144AAB590 | **0x144AA85B0**; `mulss` by `Value` at 0x144AA864A; no table and no registry returns `Value`, invalid, at 0x144AA8714 |
| `ApplyCooldown`, vtable slot +0x3B0 | **0x1450D9990**; `IsValid` 0x1450D9A4B; `operator!=` against the default 0x1450D9A7C; `CooldownTags` count 0x1450D9A89; charges above 1 0x1450D9AC4; `CooldownEffectBaseClass` 0x1450D9BE8 |
| Charge class has `HasDuration` | 0x1450E23F0, `cmp byte [rax+0x30],2` at 0x1450E24AB |
| `ChargeGameplayEffectClass` +0x618, `FreeChargeOwnedAnyTags` +0x620 | getter 0x144FEC290 at vtable +0x508 |
| Native `GetMaximumCharges` returns 0 | 0x1450E18E0 |

Decoded against **27271866**, behind the charge entry of `NativeDurationReads` in `CooldownScaling.cs`:

| What | Where |
| --- | --- |
| `ApplyCooldown`: the charge class for a class with a duration and an ability above 1 charge, otherwise the cooldown class | **0x14508BD20**; duration test 0x145094480, charges above 1 0x14508BE53 |
| Cooldown spec builder for both classes: `(1 - CooldownReduction) × ((base + pre) × multipliers + post)` | **0x145094C00** |
| `CRChargeEffect` constructor, `CRCooldownReductionMagnitudeCalc` as the duration calculation | **0x145099260** |
| `CRCooldownReductionMagnitudeCalc` returns 1 - `CooldownReduction` | **0x14509CE30** |

## Cooldown spec and charms

Decoded against **26320967**, behind the relic cooldown factor in `docs/cooldown-haste.md`:

| What | Where |
| --- | --- |
| Cooldown spec builder, called by `ApplyCooldown` at 0x1450D9DC1 | **0x1450E2B40** |
| Duration `spec.Duration × ((CooldownDuration + pre) × multipliers + post)`, spec `Duration` +0x50 | `addss` 0x1450E2F8A, `mulss` 0x1450E2F8F, `addss` 0x1450E2F94, `mulss` 0x1450E2FA0, `SetDuration` 0x144A8F3F0 called at 0x1450E3006 |
| `CooldownPreAdditives` +0x478, `CooldownMultipliers` +0x488, `CooldownPostAdditives` +0x498: stride 0x30, `RequiredGrantedTag` +0x28 | loops at 0x1450E2E31, 0x1450E2EB0 and 0x1450E2F30; tag count test 0x1452EDE40 |
| `CrGetAllActiveEffectsForQuery(Query, out Handles)`, exec thunk 0x144F5FA30 | **0x14521FDC0** |
| Process-wide map of active effect handle to owning component: stride 0x18, weak component pointer +8 | global **0x149F6FFB0**, getter 0x144A7A460, owner lookup 0x144A7AF50 |
| Query filter over every element of that map: `GetActiveGameplayEffect` 0x144A0D7B0, `FGameplayEffectQuery::Matches` 0x144A82910 | **0x14520FD10**, loop at 0x145210140 |
| `GetFirstValidActiveEffect`, exec thunk 0x144F6C2E0 | **0x145236180** |
| `GetActiveEffectClass`: spec `Def` +0x18, `ClassPrivate` +0x10; exec thunk 0x144F67DB0 | **0x145231E20** |
| `CheckIfCharmIsReady`, exec thunk 0x144F5BCD0: the owner's tag `CharacterStatus.Charm.Charm0Ready` or `Charm1Ready` | **0x145219E90**; tag globals 0x14A3CA260 and 0x14A3CA268 |
| Charm ready setter, true when both equipment slots of the charm's pair hold an item | setter **0x14536DB30**, caller 0x14536F1C0, slot pairs at 0x148D4D14C |
| `AuthRegisterAbilityTimeWithEffectForOwningAbility` keeps each applied effect handle under the ability's spec handle, in the component's map at +0xD8 | 0x1452593A0, append at 0x145259644 |

## Activation checks

Decoded against **26320967**, the activation checks of `UCRGameplayAbility`, written up in `docs/cooldown-haste.md`:

| What | Where |
| --- | --- |
| `CanActivateAbility`: tag requirements, `CheckCooldown` (vtable +0x3A8), global cooldown check, `CheckCost` (+0x3B8) | **0x1450DAB50**; calls 0x1450DACE5, 0x1450DAD7D, 0x1450DAD91, 0x1450DADC3 |
| Global cooldown check: passes for `AbilityLogic.IgnoreGlobalCooldown` (tag global 0x14A3CA0F0) and for an ability with no `GlobalCooldownGameplayEffectClass`; otherwise the owner's tags against the class's granted tags | **0x1450DC780**; null return of the getter at 0x1450DC801 |
| `GlobalCooldownGameplayEffectClass` +0x3C0, getter of its granted tags (class default object +0xA48) | 0x1450E16D0 |
| Global cooldown application, nothing with no class | 0x1450E2870 |
| `CheckCooldown`: effects with a `CooldownType` asset tag granting a `CooldownTags` tag or `Cooldown.Padding` | **0x1450DBF50**; tag globals 0x14A3CA4D8 `CooldownType`, 0x14A3CA4E0 `.Regular`, 0x14A3CA4F0 `.Interrupt`, 0x14A3CA4F8 `.SpamProtection`, 0x14A3CA500 `.Padding`, 0x14A3CA508 `.Charge`, 0x14A3CA738 `Cooldown.Padding` |
| `BlockedByPaddingCooldown` +0x530, constructor default false | test 0x1450DC32E, store 0x1450D7F10 |
| Padding cooldown application from `ApplyCooldown`: `PaddingCooldownEffectBaseClass` +0x4D8, `PaddingCooldownDuration` +0x4E0 | 0x1450DA5D0, called at 0x1450D9E8D |

## Casting and channeling

Decoded against **26320967**, `CRAbilityTask_ServerCasting` and `CRAbilityTask_ServerChanneling`, written up in
`docs/casting-and-channeling.md`, behind the `channelingData` flags of `AbilityTaskReads.cs`:

| What | Where |
| --- | --- |
| `ServerStartCasting`, exec thunk 0x144F1A680; `Duration` +0xB0 from `ModifyCastingDuration`, `CastSpeed` +0xB4 `clamp(rate, 0, 999)` | **0x145121260**; 0x14512137D, 0x14512139D to 0x1451213AD |
| `ServerStartChanneling`, exec thunk 0x144F1C070; `rate = clamp(rate, 0.0001, 999)`, `ScaledDuration` +0xB0, `TickInterval` +0xB4 `/ rate` | **0x145121540**; 0x14512167F, 0x1451216CC, 0x1451216FD |
| `ModifyCastingDuration`, `ModifyChannelingDuration`: callers by name, native bodies return the input (ability vtable +0x4C8, +0x4C0) | 0x144FEC850, 0x144FEC8F0; 0x1450E30F0; names 0x14A3ACC68, 0x14A3ACC70 |
| Ability time rate for an ability instance, and for a class default object with a component | 0x1450E06E0, 0x1450E0910 |
| End montage delay: first `AnimNotify_CastEndMarker` (class getter 0x144F19050) of the montage's notifies (+0x80, stride 0xB8), `WaitDelayCR` 0x14512E940 | cast 0x145121460 to 0x1451214C2; channel 0x1451217D0 to 0x145121830 |
| Cast task `Activate`: `CRCastingGameplayEffect` (0x144FF4380), `SetDuration(Duration / CastSpeed)`, removal handler, time change handler | **0x14511BE30**; 0x14511C06B to 0x14511C077; 0x14511EFC0; 0x14511EE30 |
| Channel task `Activate`: `CRChannelingGameplayEffect` (0x144FF4430) or `CRInfiniteChannelingGameplayEffect` (0x144FF44E0), tick count, looping timer with first delay -1 or 0.01 | **0x14511C300**; 0x14511C8CB to 0x14511C935; 0x14511CAE2 |
| Channel tick timer body; expiry handler with the remaining ticks, the partial tick and `OnFinished`; time change handler | 0x145120A20; **0x14511F270**; 0x14511F030 |
| `OnLoopTimerExpired` of the cast and of the channel; `OnDestroy` of each | 0x145120770, 0x145120820; 0x145120190, **0x1451202F0** |
| `EstimateChannelValues`, `ForceMarkChannelComplete`; native tables | 0x14511E000, 0x14511E810; 0x148ABE700, 0x148AC0880 |
| Channel task: `OnTick` +0x90, `OnFinished` +0xA0, `TickImmediately` +0xB8, flags +0x100 (bit 0 `ContinuousChannel`, 2 `Interruptible`, 5 `EnablePartialTicks`, 6 `AllowSpellPushback`), effect handle +0x104, start time +0x10C, tick count +0x110, ticks remaining +0x114, partial tick +0x118, timer +0x120, complete +0x129, delay task +0x130 | reflection records from 0x148ABF7A0 |
| Cast task: `OnFinished` +0x90, flags +0xF0 (bit 0 `ShowOverhead`, 1 `Interruptible`, 2 `AllowSpellPushback`), effect handle +0xF4, end montage played +0xFC, finished +0xFD, delay task +0x100 | reflection records from 0x148ABCC40 |
| `CRChannelingTaskData` (0x80): `ContinuousChannel` +0x00, `ChannelingDuration` +0x08, `ChannelingTickInterval` +0x30, `TickImmediately` +0x78, `ScaleDurationWithAbilityTimeRate` +0x7C, `EnablePartialTicks` +0x7E, `AllowSpellPushback` +0x7F; `CRCastingTaskData`: `CastingDuration` +0x00, `CastEndAnimMontage` +0x30, `Interruptible` +0x39 | reflection records from 0x148ABE840 and 0x148ABC1C0 |
| `EffectVisualization.OverheadStatus`, `EffectLogic.UninterruptibleCast`, `EffectLogic.NeverShowInterruptOnCastBar`, `EffectLogic.Dynamic.NoSpellPushback` | tag globals 0x14A3CA2B0, 0x14A3C9ED0, 0x14A3C9ED8, 0x14A3C9F78 |

## Ability cancel

Decoded against **26320967**, the cancel of abilities by an applied effect, written up in
`docs/casting-and-channeling.md`:

| What | Where |
| --- | --- |
| `CRCancelAbilitiesBlockedByThisEffectsParentExecution`: vtable 0x148B3C718, execute +0x2D0; granted tags (+0xA48) of the context's `RootGEDef` (+0x98) | **0x1451085F0** |
| `RootGEDef` written at the application of an effect with an `AdditionalEffectsGameplayEffectComponent` (class getter 0x1449D01E0) | 0x1452D1229 to 0x1452D128A, in 0x1452D0F50 |
| Filter: with `AbilityType.Skill` (0x14A3C9FB0) or `Ability.Skill`, without `AbilityLogic.AtomicExecution` (0x14A3CA0C8) | 0x1450CB280; without-tags form 0x1450CAF20, execution 0x145108570 |
| Component cancel loop over the activatable abilities (+0x500, stride 0xF0): `AbilityTags` (+0xB0), `ActivationBlockedTags` (+0x248, getter 0x1450E0B30) | **0x1452D21A0**; blocked test 0x1452D23E2 to 0x1452D2483 |
| Per-ability cancel: `CancelAbility` (vtable +0x330) on each active instance, then `ApplyCooldown` (+0x3B0) for a committed ability | 0x1452D1F50; calls 0x1452D20ED, 0x1452D2136 |
| Engine `CancelAbility`: `CanBeCanceled` (+0x338), `EndAbility` (+0x470) with `bWasCancelled` | 0x1449DA700; 0x1449DA94B |
| `CRGameplayAbility` flags +0x414: bit 0 ended, 1 committed, 2 cooldown applied; `CommitAbility` (+0x370), `ActivateAbility` (+0x448), `EndAbility` (+0x470) | 0x1450DC8F0, 0x1450D95A0, **0x1450DCC60** |
| `EndAbility`: global cooldown effect removed for a cancelled ability not committed; `ApplyCooldown` under `CCP_OnAbilityEnd` (`CooldownCommitmentPolicy` +0x3C8 = 2) | 0x1450DCD26 to 0x1450DCDB1; 0x1450DCDB6 to 0x1450DCDF0 |
| `CharacterStatus.IgnoreMoveInput`, `.IgnoreActionInput`, `.IgnoreRotationInput`, `.Silenced`, `.Uninterruptible` | tag globals 0x14A3CA1A8, 0x14A3CA1B0, 0x14A3CA1B8, 0x14A3CA200, 0x14A3CA210 |

## Delay task

Decoded against **26320967**, the wait of `WaitDelayCR`, read by `EndAbilityPaths.cs` and written up in
`docs/ability-end-delays.md`:

| What | Where |
| --- | --- |
| `CRAbilityTask_WaitDelay::WaitDelayCR(OwningAbility, Time, ScaleTimeWithAbilitySpeed)`; name literals `WaitDelayCR` 0x148AD1AA0, `ScaleTimeWithAbilitySpeed` 0x148AD1A80 | **0x14512E940** |
| `ScaleTimeWithAbilitySpeed` true: task `Time` (+0x90) is `Time / factor`, divided once in the factory | `test bpl,bpl` 0x14512EA06, factor call 0x14512EA0E, `divss` 0x14512EA19, store 0x14512EA1D |
| `ScaleTimeWithAbilitySpeed` false: `Time` stored unchanged | 0x14512EA2D |
| Ability time factor: 1.0, the owner's `Haste` under `ScaleTimeWithHaste` (+0x3B8 bit 0), then `+ AttackSpeed - 1` under `ScaleTimeWithAttackSpeed` (bit 1) | 0x1450E06E0; tests 0x1450E0710, 0x1450E07A1; `addss` 0x1450E07F0, `subss` 0x1450E07F7 |
| Task `Activate`: `Time` above 0 sets a timer; `Time` of 0 or less ends the task and broadcasts the delegate at +0x80 in the same call | 0x145125D70; `comiss` 0x145125D9C, broadcast 0x145126028 |
| `InterruptCooldownDuration` +0x4A8, `InterruptCooldownEffectBaseClass` +0x4D0: constructor default `Value` 0, no table, row or registry | `UCRGameplayAbility` constructor 0x1450D7D60, stores 0x1450D7E7E to 0x1450D7EA3 |

## Ability time rate

Decoded against **26320967**, the attributes of the ability time rate and the partial channel tick, behind `haste` and
`attackSpeed` in `CreatureStats.cs` and written up in `docs/casting-and-channeling.md`:

| What | Where |
| --- | --- |
| `CRBasicAttributeSet` static class (size 0x430), constructor | 0x144F04090, **0x1450BB750** |
| `Haste` +0xF8: base +0x100 and current +0x104 both 1.0 | stores 0x1450BB89E, 0x1450BB8A8; reflection record 0x148AA0D00 |
| `AttackSpeed` +0x2A8: base +0x2B0 and current +0x2B4 both 1.0 | stores 0x1450BBABE, 0x1450BBAC8; reflection record 0x148AA13C0 |
| Time rate reads: `Haste` property global 0x14A3C0728, `AttackSpeed` 0x14A3BFF98, `GetNumericAttribute` 0x144A10E50 | calls 0x1450E077B, 0x1450E07E6 |
| `CRAbilityTask_TargetedNPCCast::ServerTargetedNPCCast`, exec thunk 0x144F24FC0: its cast is a `ServerStartCasting` call | **0x14512B9C0**, call 0x14512BADD |
| Channel expiry: `EnablePartialTicks` test, `partial` (+0x118) against 1e-8, `OnTick(partial)`, `OnFinished(0)` | 0x14511F2CE, 0x14511F2E4, 0x14511F2F4, 0x14511F333 |
| `SetDynamicDuration` (`ChannelingDuration` +0x08), `SetDynamicTickInterval` (`ChannelingTickInterval` +0x30); exec thunks 0x144F1C520, 0x144F1C660 | 0x145121B30, 0x145121B40 |
| `FScalableFloat::SetValue`: `Value` stored, curve table, row and registry cleared | 0x144AB46C0 |
