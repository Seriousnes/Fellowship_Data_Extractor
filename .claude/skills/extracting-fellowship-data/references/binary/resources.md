# Binary addresses: Mana and Spirit

## Mana regeneration timer

Decoded against **26320967**, the Mana regeneration timer and the timer manager, written up in
`docs/mana-regen-tick.md`:

| What | Where |
| --- | --- |
| `CRBasicAttributeSet`: `MaxMana` +0x88, `Mana` +0x98, `ManaRegenRate` +0xA8 (constructor 1), `ManaRegenTickTime` +0x2E8 (constructor 0) | records 0x148AA0B40, 0x148AA0B80, 0x148AA0BC0, 0x148AA14C0; stores 0x1450BB867, 0x1450BBB1D |
| `CRHeroAttributeSet` (character +0x1010): `OutOfCombatManaRegenRate` +0x168, `OutOfCombatManaRegenTickTime` +0x178 | records 0x148C0F400, 0x148C0F440 |
| Character's current `Health` (vtable +0xA18), `Mana` (+0xA40), `MaxMana` (+0xA48) | 0x1452EC370, 0x1452EC980, 0x1452EC9B0 |
| In combat test: count of `CharacterContext.InCombat` (tag global 0x14A3CA108) in the component's tag map | 0x1452EB660 |
| Start of the Mana regeneration timer (vtable +0xAA0): handle at character +0xA78, no loop, first delay -1, time `ManaRegenTickTime` or `OutOfCombatManaRegenTickTime` | base 0x1452F3090, hero **0x145316A30**; `SetTimer` call 0x145316B3B |
| Hero's tick: alive, `Mana < MaxMana`, `min(Mana + MaxMana x rate, MaxMana)` as the base value, timer set again | **0x1453096E0** (thunk 0x14530C6F0); `mulss` 0x14530979D, `minss` 0x1453097D6, 0x145309803, 0x145309838 to 0x145309905 |
| Base character's tick callback | 0x1452E59A0 |
| Base character `BeginPlay` (vtable +0x3A0) starts the Health (+0xA98) and Mana (+0xAA0) timers; `EndPlay` (+0x3A8) clears them | 0x1452E54B0, calls 0x1452E5630, 0x1452E563C; 0x1452E92E0 |
| Mana change handler (vtable +0xAA8): Blueprint event, timer start under `ResetManaRegenOnManaUse` (character +0xD04 bit 0) for a change below 0 | **0x1452ED940**; called from `PostGameplayEffectExecute` at 0x1450C4A41 |
| `ResetManaRegenOnManaUse`, `ResetHealthRegenOnDamageTaken` (bit 1): records, bit setters | 0x148B4B3A0, 0x148B4B3E0; 0x144F85020, 0x144F85030 |
| `FTimerManager::SetTimer`: rate of 0 or less sets none, first delay below 0 takes the rate, active with `InternalTime + rate` after this frame's tick, else pending with `rate` | **0x144042D80**; 0x144042E20, 0x144042F2F, 0x144042F57 to 0x144042F64, 0x14404300A |
| `FTimerManager::Tick`: `InternalTime` (+0x140) `+= DeltaTime`, expiry for `ExpireTime < InternalTime`, call count, `LastTickedFrame` (+0x150), pending timers `+= InternalTime` | **0x144057ED0**; 0x144057F43, 0x1440580D6, 0x14405815B to 0x14405818F, 0x1440584A5, 0x144058685 to 0x1440586AD |
| `UWorld::Tick`: tick groups 0 to 4, timer manager, tick groups 5 and 6 | **0x143B79680**; 0x143B79F7E to 0x143B7A014, 0x143B7A097, 0x143B7A17F, 0x143B7A19F |
| Item stat application: `ManaRegenTickTime` and `OutOfCombatManaRegenTickTime` base `/ (1 + value)` of `ECRItemStat` `ManaRegen` (7) | 0x14536B54F to 0x14536B58F, 0x14536B6A5 to 0x14536B6E5; conversion 0x14539DE80 |
| Config: `NetServerMaxTickRate=30` | `Engine/Config/BaseEngine.ini`, `[/Script/OnlineSubsystemUtils.IpNetDriver]` |

## Spirit attributes and the resource log line

Decoded against **26320967**, the Spirit attributes and the attribute resource log line, written up in
`docs/hero-threat-targeting-spirit-and-resource-lines.md`:

| What | Where |
| --- | --- |
| `CRHeroAttributeSet`: `Spirit` +0x88, `SpiritPoints` +0xA8, `MaxSpiritPoints` +0xB8, `SpiritGenerationDamage` +0xC8, `SpiritGenerationHeal` +0xD8, `SpiritRefundChanceScale` +0xE8, `SpiritRefundChanceFlatIncrease` +0xF8, `SpiritRegenRate` +0x188, `SpiritRegenPeriod` +0x198 | records from 0x148C0F080 |
| Hero set virtuals (vtable slots from 0x148C11B58): `PreGameplayEffectExecute`, `PostGameplayEffectExecute`, `PreAttributeChange` | 0x1450F1820, **0x1450F0BA0**, 0x1450F1140 |
| `SpiritPoints` attribute getter; clamp to 0 and `MaxSpiritPoints` | 0x1450EDAC0; 0x1450F0D94 to 0x1450F0DDF |
| `GetSpiritRefundChance`, exec thunk 0x14509F2A0 | **0x145311670** |
| Spirit regeneration tick, timer start (handle hero +0x1080) | **0x145309990**, 0x145316BD0 |
| Hero `OnReviveSpiritPointRetainFactor` +0x1030, `TimerExpiredSpiritBonusFactor` +0x1058, `GenericTriggerEffects` +0xFB0, `CustomSpiritProcBonusEffect` +0x11E0 | records from 0x148CF8EF0 |
| `CRGameStateDungeon` static class, difficulty test, time test | 0x144FF88F0, 0x1453512D0, 0x145351320 |
| `CRNpcAttributeSet` (AI character +0xD48): `KillScore` +0x38, `SpiritPointValue` +0x48; static class; kill score getter | 0x14503B970; 0x145155A60 |
| `GetPrimaryAttributeValue` body: `Strength` +0xB8, `Agility` +0xC8, `Intellect` +0xD8 of the basic set | 0x1453115B0 |
| `CRBasicAttributeSet` virtuals (vtable 0x148AA4CE8 +0x2D0 to +0x2E8): `PreGameplayEffectExecute`, `PostGameplayEffectExecute`, `PreAttributeChange`, `PostAttributeChange` | 0x140BB4D10, 0x1450C45C0, **0x1450C4C00**, 0x1450C3FB0 |
| `CRManaGainCalculation` execution; `SetByCallerTags.Mana` | 0x1450DF530; 0x14A3CA5C0 |
| `RESOURCE_CHANGED` writer for an attribute: `EffectLogic.NoLogging` test, type by attribute (record +0xF0), amounts | **0x145297E00**; 0x145297EC3, 0x145297F56 to 0x14529807C, 0x145298157 to 0x1452981E1 |
| Combat events of a health change: target's sender (hero vtable +0xB18), source's sender (+0xB20) | 0x1452E4500, 0x1452E4900 |
| `DAMAGE_ABSORBED` writer's logger tests, amount truncation, queue call; record constructor; reader routine | 0x145295A0F to 0x145295A49, 0x145295CD1, 0x145295D4D; 0x14526F300; 0x1452AB150 |
| Log queue; logger getter (`CRAdvancedCombatLogServer`, class 0x144F32270) | 0x1452AE960; 0x1450D4DC0 |
| Stagger hook's `DAMAGE_ABSORBED` lines, one for each `CachedStaggerContributions` entry (weight +0x298) | 0x1452C881A to 0x1452C888B |
