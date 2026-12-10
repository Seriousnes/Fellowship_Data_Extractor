# Binary addresses: combat log

## Combat log ids

Decoded against **26320967**, implemented in `CombatLogIds.cs` and written up in `docs/combat-log-ids.md`:

| What | Where |
| --- | --- |
| `HealthChangedInfo` fill: `InstigatingAbilityClass` +0x40 from the effect context's ability (context +0x18), `InstigatingEffectClass` +0x48 from the spec's effect | **0x1450E3600**; 0x1450E3685, 0x1450E36D2 |
| Log record's `AbilityClass` from the event's ability class, replaced by its `LogAsADifferentAbility` (`CRGameplayAbility` +0x610); the form taking an ability instance | **0x145299170**, read 0x145299285; 0x145299390 |
| `CRCombatLogAbilityEffectData`: id +0x00, name +0x08, source ability id +0x20, duration flag +0x28, auto attack flag +0x29, `AbilityClass` +0x30, `EffectClass` +0x38; text `{0}\|"{1}"\|{2}` | text 0x1452851D0, literal 0x148D35098 |
| Flags and resolve of a damage record's `InstigatingAbilityEffectData` (record +0x108): `DurationPolicy` not `Instant`, `AbilityType.AutoAttack` (0x14A3C9FA8) or `Ability.AutoAttack` (0x14A3CAA10) | **0x1452AE480**, called at 0x1452AB2AF; 0x1452AE5F9, 0x1452AE694, 0x1452AE6F0 |
| Id resolver: effect id for a `CRGameplayEffectDamage` with a duration, or with `AlwaysUseVisualDisplayName` (+0xAC0) and a `VisualDisplayName` (+0xAB0) on no auto attack; else the named ability's id; else the effect's | **0x145285FC0**; 0x1452860FA, 0x1452863D3, 0x1452865D2, 0x145286769, 0x145286959 |
| `CRCombatLogEffectData` resolver (aura lines), `CRCombatLogAbilityData` resolver (cast lines) | 0x145286AB0, 0x145285DC0 |
| `CRCombatLogGuidSubsystem`: getter, class name to id lookup (map +0x30, `_C` removed), builder over `Content/guid` (first line 0 tags +0xD0, 1 classes +0x30, 2 strings +0x80), row parser | 0x1452AB840, **0x1452AB8D0**, 0x1452ABF80, 0x1452A80A0 |
| `CRAbilityDataSubsystem`: getter, `AbilityDataMap` (+0x30, element 0x1E0) name lookup, default data +0x90, populator keyed by `GameplayAbilityAsset` and `AdditionalGameplayAbilityAssets` | 0x1450CD0A0, 0x1450CD280, **0x1450C7FE0** (inserts 0x1450C8459, 0x1450C84CD) |
| Literals `Invalid Ability Data`, `Unnamed DoT` | 0x148D2A698, 0x148D350B8 |
| Damage record constructor, its text function, the event names by `Flags` (+0x90) and `DamageTypeFlags` (+0x91) | 0x14526F780, **0x145275470** |
| Record reader by schema, the dispatcher by record type, the line writer (timestamp, text, newline) | 0x1452AA370, 0x1452A8260, 0x1452A0AD0 |
| `CRGameplayEffectDamage` constructor stores `AlwaysUseVisualDisplayName` false | 0x1450E8528 |
| `GameplayEffectUIData_BuffDebuff` `Name` +0x28; the effect's UI data component getter | 0x144F09F40 (class), 0x1449EECC0 |
| Logger's registration of a character: `OnActiveGameplayEffectAddedDelegateToSelf` (+0x1A0) bound to the applied handler, each active effect replayed | 0x145293BEB; bind 0x145293F6C, replay 0x14529429E |
| Applied handler (`EFFECT_APPLIED`, record type 0xC): active effect of the handle, tag test over the effect's cached asset tags (+0xA28), handlers of the other lines bound | **0x145295100**; 0x145295147, 0x145295162 to 0x1452951C7 |
| Tags of the test: `Effect.Buff`, `Effect.Debuff` (literals 0x148D34608, 0x148D34620), `EffectVisualization.Icon` (0x14A3CA2B8), `EffectVisualization.IconOnPartyUnitFrame` (0x14A3CA2C0) | container getter **0x145292650** |
| Removal handler (`EFFECT_REMOVED`, event set +0x18), stack change handler (`EFFECT_REFRESHED`, record type 0xD, +0x30), handler of the delegate at +0x60 (`EFFECT_REMOVED` on a true flag), dispel line (record type 0xE) | 0x145296DC0, 0x145296AE0, 0x1452968E0, 0x145296634 |
| Effect event record fill, its prepare (a record whose effect data does not resolve is left out), the text function with the three event names | 0x14528E2E0, **0x1452AE130** (0x1452AE1CE), 0x145275E30 |
| `EffectLogic.System` tag global, with no reader in the logger | 0x14A3C9EC0 |

No routine of the executable has the immediate 1,000,000 in the combat log code. Fellowship Logs adds it to the id of a
line logged under an effect.
