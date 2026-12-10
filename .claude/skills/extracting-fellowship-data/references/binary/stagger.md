# Binary addresses: Stagger

## Stagger component

Decoded against **26320967**, `CRStaggerActorComponent` (character +0xF78), behind `settings.json` `stagger`
(`StaggerComponent.cs`):

| What | Where |
| --- | --- |
| Vtable; `BeginPlay` +0x3C0, `TickComponent` +0x3D8, `OnStaggerChanged` broadcast +0x4B8 | 0x148C9A4A8; **0x1452C3990**, **0x1452CDD70**, 0x1452C97D0 |
| Fields: `StaggerPeriodRef` +0xA8, `StaggerDurationRef` +0xD0, `StaggerMaxHealthPercentage` +0xF8 (all `FScalableFloat`), `DamageEffectClass` +0x120, `DamageEffectSetByCallerTag` +0x128, `CurrentStagger` +0x140, damage spec +0x158, last tick +0x168, period countdown +0x16C, buckets `TArray<float>` +0x178, `CachedStaggerContributions` +0x188 | reflection records from 0x148C98F60; constructor 0x1452C2320 |
| Rows: `BP_PlayerCharacter` `StaggerActorComponent` binds `Stagger.Period`, `Stagger.AmountOfBuckets`, `Stagger.MaxHealthPercentage`, `GE_Shared_Stagger_Damage`, `SetByCaller.Damage`; no hero Blueprint overrides them | asset |
| Bucket count `ceil(StaggerDurationRef)`, `SetNumZeroed` | 0x1452C3DB4 to 0x1452C3E1D |
| Natives: `AuthClearStagger`, `AuthUpdateStagger(StaggerDelta, ShouldUpdateStaggerDamage)`, `AuthUpdateStaggerAndLog`, `UpdateStaggerDamage` | 0x1452C3510, **0x1452C3540**, 0x1452C3670, **0x1452CF830**; table 0x148C9A9B0 |
| Pool setter: `clamp(cur + Δ, 0, cap)`, unchanged value returns at once; flag set calls the bucket update with the Δ taken | 0x1452C3580, 0x1452C35EF to 0x1452C3618, 0x1452C364E |
| Bucket add: countdown 0 takes `Period` (first add only); `f = countdown / Period`; first bucket `Δ·f/(n−1+f)`, others `Δ/(n−1+f)` | 0x1452CF884 to 0x1452CF9AA |
| Bucket removal (Δ ≤ 0): every bucket × `max(sum + Δ, 0) / sum`, × 0 when sum ≤ 0.0001 | 0x1452CF9C2 to 0x1452CFAF2 |
| Tick: authority, `CurrentStagger > 0` else return before the countdown moves; countdown −= dt; on expiry pop bucket 0, shift, deal `min(bucket0, CurrentStagger)` when bucket0 > 0, `CurrentStagger −= bucket0` (flag 0), countdown += Period | 0x1452CDD80 to 0x1452CDE68; deal 0x1452C3380 (`AssignTagSetByCallerMagnitude` 0x1449FE350, apply 0x1449FE3F0) |
| Damage hook part, flag 1; heal hook for `EffectLogic.HealAffectStagger` (0x14A3C9F88): Δ = −min(heal × `StaggerHealReductionFactor`, CurrentStagger), heal less by it | 0x1452C87D5; 0x1452C8900, call 0x1452C8B0B |
| `CRModifyStaggerExecution`: `SetByCaller.Stagger` to `AuthUpdateStaggerAndLog` with flag 1 | 0x1451091E0, call 0x145109383 |
| Hero death override clears Stagger before the base death (+0x92D, `EffectLogic.RemoveOnDeath`) | 0x145312310 (vtable entry 0x148CFC7A8), call 0x145312378; base 0x1452ED190 |

## Cap, removals and log line

Decoded against **26320967**, the Stagger pool's cap, removals and log line, behind the `stagger` texts in
`StaggerComponent.cs` and the `staggerDeltas` of `StaggerDeltas.cs`, written up in `docs/stagger.md`:

| What | Where |
| --- | --- |
| Setter cap, for Δ ≥ 0 alone: owner (component +0x98) cast to `CRFellowshipCharacter`, `StaggerMaxHealthPercentage` at level 0 × virtual +0xA38 | 0x1452C3589 to 0x1452C35EF; class getter 0x14509CBB0 |
| Cap under the pool: Δ = 0 and return. New pool over the cap: Δ −= new − cap | 0x1452C35F3 to 0x1452C3602; 0x1452C3604 to 0x1452C3618 |
| `CRFellowshipCharacter` vtable (constructor 0x145308740); +0xA38 is the current `MaxHealth` (attribute set character +0x898, attribute +0x38, `GetCurrentValue` 0x1421D97D0) | 0x148CFBD20; 0x1452EC9A0 |
| Damage hook: factor getter `StaggerDamageAdditionFactor`, `H −= Δ taken`, a `DAMAGE_ABSORBED` line of Δ taken × weight (entry +0x298, stride 0x2A0) | 0x1452C76E0; 0x1452C87E9 to 0x1452C87FA; 0x1452C887C |
| Heal hook: `Role` (+0x170) authority, target = owner, `EffectType.Environmental` returns, `EffectLogic.HealAffectStagger` required, factor getter `StaggerHealReductionFactor`, factor ≤ 0 returns, `clamp(heal × factor, 0, CurrentStagger)` | 0x1452C8932, 0x1452C8971, 0x1452C897A, 0x1452C89F2, 0x1452C7790, 0x1452C8AB6, 0x1452C8ACE to 0x1452C8AEA |
| `CRHeroAttributeSet` constructor: `StaggerDamageAdditionFactor` +0x218 and `StaggerHealReductionFactor` +0x228, base and current value 0 | **0x14500A430**, stores 0x14500A503, 0x14500A50A; records 0x148C0F6C0, 0x148C0F700 |
| `CRModifyStaggerExecution`: transient magnitude of `SetByCaller.Stagger` (tag global 0x14A3CA5E8), the target avatar's component (+0xF78), no other factor | 0x145109278, 0x145109367 to 0x145109383 |
| `AuthUpdateStaggerAndLog`: setter, combat logger, meters call for a removal with an ability and an effect (`StaggerModData`: source, target, `InstigatingAbility`, `InstigatingGameplayEffect`) | 0x1452C3699, 0x1452C36E1, 0x1452C37B2 (0x14527D320) |
| Stagger change log writer: event variant 0xA, the variant of the attribute resource writer 0x145297E00 (`RESOURCE_CHANGED`); type byte 7 at record +0xF0, amount `round(new × 100)` +0xF4, change +0xF8, maximum and overcap −1 | **0x145298560**, 0x145298685 to 0x1452986DD; queue 0x1452AE960 called at 0x145298985 |
| Every caller of the setter and of the logging form | 0x1452C3531 clear, 0x1452C87E4 damage hook, 0x1452C8B0B heal hook, 0x1452CDE4D tick, 0x1452C3699; 0x145109383; exec thunks 0x14505E495, 0x14505E568, 0x14505E69B, 0x14505EE5F |
| Period routine: the Haste division has no `EffectType.Dot` or `EffectType.Hot` test before it | 0x1452D5C70, `divss` 0x1452D5E0B |
| `UGameplayEffect.ConditionalGameplayEffects` +0x2A0 (record 0x1489892B0, deprecated): constructor and destructor alone in the ability module | 0x144A63B62, 0x144A6518C |
| `HealthChangedInfo` field names: `TotalHealthChange`, `OverHealOrOverKillAmount`, `MitigatedDamage`, `AbsorbedDamage`, `BlockedDamage` | literals from 0x148AAF108 |
