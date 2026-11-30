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
