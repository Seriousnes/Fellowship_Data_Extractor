# Butterfly tie order, delayed effect application and Spirit point grants

Three rules behind Sylvie's pink butterflies, her Spirit proc and her Spirit points. Every address is from the build
26320967 shipping executable, read by static disassembly. Every Blueprint offset is from the listing of the named
function.

## The pink butterfly on a tie

`BPFL_Mosse_Butterfly_Utils.AcquirePinkButterflies(Amount, Character, IgnoreEffectHolder)`
(`/Game/Abilities/Heroes/Mosse/ButterflyShared/`):

```
EffectHandles = Mosse_GetAllOutgoingActiveEffectsWithAssetTags(Character,
    with [CustomAssetTags.Mosse.Butterfly.Pink], without [CustomAssetTags.Mosse.Butterfly.Occupied], all true)   # offset 5
fewer than Amount handles: Success false                                                 # offsets 265, 1405
for each handle, in the array's order:                                                   # offsets 363 to 2242
    score = -1                         with CustomAssetTags.Mosse.Butterfly.Idle         # offsets 1189, 1246
            2                          for a target equal to IgnoreEffectHolder          # offsets 690, 1134
            1 - Health / MaxHealth     of the effect's target otherwise                  # offsets 728 to 1088
    NormalizedHealths.Add(score)                                                         # offset 1292
Amount times:                                                                            # offsets 1499 to 2098
    i = CrGetLowestValueIndex(NormalizedHealths as float)                                # offsets 1621, 1658
    EffectHandlesOut.Add(EffectHandles[i])                                               # offset 1863
    NormalizedHealths[i] = 1000                                                          # offsets 1941, 1968
```

`Mosse_GetAllOutgoingActiveEffectsWithAssetTags` (`BPFL_Mosse`) calls
`GetAllActiveEffectsWithAssetTags` on `Character`'s `CROutgoingEffectCacheComponent` (offset 156).

### `CrGetLowestValueIndex`

`CRBlueprintLibrary::CrGetLowestValueIndex(Values)` is 0x1452213B0 (exec thunk 0x144F60C30, native table entry
0x148B30F10, name literal 0x148B24208). `Values` is a `TArray<float>`.

```
best = FLT_MAX (0x147CCE8D8), index = -1                           # 0x1452213BE, 0x1452213C3
for i from 0 upward:
    if best > Values[i]: index = i, best = Values[i]               # comiss 0x145221480, cmovbe 0x145221489,
                                                                   # minss 0x145221485
return index
```

The loop at 0x1452213F0 takes four elements a pass with the same compare (`comiss`, `cmovbe`, `minss`), and the loop
at 0x145221477 takes the rest. `cmovbe` keeps the earlier index for `best <= Values[i]`, so a value replaces the
lowest for a strictly lower value alone.

- Equal lowest values return the first index of them.
- An empty array returns -1.

### `GetAllActiveEffectsWithAssetTags`

`CROutgoingEffectCacheComponent::GetAllActiveEffectsWithAssetTags(WithAssetTags, WithoutAnyAssetTags,
AllWithTagsMustMatch, out ActiveEffects)` is 0x145279850 (exec thunk 0x14503F100, native table entry 0x148C60E08,
name literal 0x148C5E970).

```
query.EffectTagQuery (+0x68) = all of:                             # 0x145279954, 0x145279960
    AllTagsMatch (2) of WithAssetTags with AllWithTagsMustMatch,   # 0x1452798F0
    AnyTagsMatch (1) without it                                    # 0x145279A41
    NoTagsMatch (3) of WithoutAnyAssetTags                         # 0x145279934, 0x145279A82
for each handle of the component's array (+0xA8, count +0xB0), from index 0:    # 0x145279B6D to 0x145279BE7
    component = owner of the handle (0x144A7AF50)
    effect = component's active effect of the handle (0x144A0D7B0)
    if query.Matches(effect) (0x144A82910): ActiveEffects.Add(handle)           # 0x145279BBD to 0x145279BDC
```

The result is in the order of the component's array.

### The component's array

`CROutgoingEffectCacheComponent` (class registration 0x14503DCA0, size 0xC0, constructor 0x145270960, vtable
0x148C60900) has an array of active effect handles at +0xA8 and a delegate handle at +0xB8.

- **`BeginPlay`** (vtable +0x3C0, 0x145272100): for a `CRCharacterBase` owner (component +0x98) it binds 0x14527DBD0 to
  `OnGameplayEffectAppliedDelegateToTarget` (+0x188) of the owner's ability system component (0x1452EBDE0) with
  `AddUObject` (0x1449EDE80, called at 0x145272185), and fills the array through 0x14521FE50 (0x14527219E) from the
  process-wide map of active effect handles (0x144A7A460).
- **Applied effect** (0x14527DBD0 `(component, target component, spec, handle)`): a handle already in the array
  returns (0x14527DC04 to 0x14527DC1E). A handle with no event set on the target component (0x144A0D650) returns
  (0x14527DC31). Any other handle goes to the end of the array (`AddUnique` 0x145261BC0, store 0x145261C30), and
  0x14527DCA0 is bound to the effect's removal delegate (event set +0x18, 0x14527DC7E).
- **Removed effect** (0x14527DCA0): every entry with the handle leaves the array, and the entries after it move down
  in their order (`memmove` 0x147A116B9 called at 0x14527DD3C, count store 0x14527DD70).
- Vtable +0x478 (0x14527DB30) removes the binding (0x14527DB9E).

The ability system component broadcasts `OnGameplayEffectAppliedDelegateToTarget` of the instigator for each
application (0x1449FD83B). A stack refresh returns the existing effect's handle (0x144A6B6F4), so a refreshed effect
keeps its place.

The array is therefore every active effect Sylvie applied, on every target, oldest application first. A removed
effect has no entry, and an effect applied again after its removal has a new handle at the end.

### The rule

`AcquirePinkButterflies` takes the butterfly of the lowest score. Among butterflies of the same score it takes the
one applied first: the earliest `GetAllActiveEffectsWithAssetTags` entry, the earliest application by Sylvie. The
scores are compared as `float`.

## `DelayEffectApplication`

Sylvie's `GA_Mosse_Passive_SpiritProcHandler` (`/Game/Abilities/Heroes/Mosse/Passive/`, a
`CRGameplayAbilityPassive`) waits for a change of her `Mana` (`WaitForAttributeChanged`, ubergraph offset 1220):

```
NewValue < OldValue                                                                      # offset 149
HeroUtils_RollForSpiritProc(owner, TriggerCue true) is true                              # offsets 221, 277
HeroUtils_ModifyResourceDelayed(owner, Delay, Mana = OldValue - NewValue, 0, 0, 0)       # offsets 349 to 452
HeroUtils_GainSpiritPoints(owner, SpiritPointGainRef)                                    # offset 629
Event.Heroes.Mosse.ProjectileTurrets.Spawn with the magnitude 1                          # offset 1145
```

- `Delay` is `SpiritProcRefundResource Delay`, the row `Hero.SpiritProcRefundResource.Delay` of `AbilityConstants`:
  0.20.
- `HeroUtils_RollForSpiritProc`'s roll is `ControlledRandomBool('RandomStream.Shared.Hero.SpiritProc',
  GetSpiritRefundChance())` (offset 652).
- `HeroUtils_ModifyResourceDelayed` (`BPL_Hero_Utils`) makes a `GE_Shared_GainSetByCallerAnyResource` spec with
  `SetByCaller.Mana`, `SetByCaller.Resource`, `SetByCaller.ResourceSecond` and `SetByCaller.ResourceTertiary`
  (offsets 52 to 536) and calls `DelayEffectApplication(EffectSpec, target data of the character, Delay)` on the
  character's ability system component (offset 676).
- `GE_Shared_GainSetByCallerAnyResource` states no `DurationPolicy`, so it has the constructor's `Instant`. Its
  `Mana` modifier is `Additive` with the set-by-caller magnitude `SetByCaller.Mana`.

The engine broadcasts an attribute change delegate inside the application of the effect changing the attribute, so
the call is in the frame of the cost. That order is from the engine's source and has no decode in this document.

`CRAbilitySystemComponent::DelayEffectApplication(Spec, TargetData, Delay)` is 0x1452D3950 (exec thunk 0x144F17220,
native table entry 0x148ABA460, name literal 0x148AB86C0):

```
owner actor (+0x3D0) has Role (+0x170) Authority, else return                            # 0x1452D396D to 0x1452D39AE
id = ++counter (0x14A3C845C)                                                             # 0x1452D39B4 to 0x1452D39C7
pending[id] = { TargetData, Spec }        (component +0x1400, entry 0x50)                # 0x1452D39D5 to 0x1452D3A22
SetTimer(pending[id] timer handle (+0x40), handler 0x1452D8B80 with id,
         rate Delay, loop false, first delay -1)                                         # 0x1452D3C09 to 0x1452D3C2E
```

- The timer manager is the world's (`UWorld::GetTimerManager` 0x1440B8620, called at 0x1452D3B23), the one
  `UWorld::Tick` ticks at 0x143B7A097.
- The rate is `Delay` as passed (`movaps xmm3,xmm6` at 0x1452D3C1F). The routine has no read of `Haste`, of the
  ability time factor (0x1450E06E0) or of any attribute.
- The handler (0x1452D8B80) takes the entry out of the map (0x1452D8C14, 0x1452D8C1E) and applies the spec to each
  target of the target data in the same call (0x145216BF0, called at 0x1452D8C3A).

`FTimerManager::SetTimer` and `FTimerManager::Tick` are in `docs/mana-regen-tick.md`. A timer set in the frame with
the timer manager's `InternalTime` `T` has `ExpireTime` `T + Delay`, and its handler runs in the timer manager's tick
of the first frame with `InternalTime` above `T + Delay`.

Sylvie's refund is therefore one world timer of 0.2 s from the frame of the cost, with no Haste and no ability time
rate, and the Mana comes in the first server frame more than 0.2 s of frame time after that frame.

### The log lines

A combat log line's time is the wall clock at the write of its record (0x145277950: the platform time 0x14130C1A0,
seconds since 1970 and milliseconds), called by the `RESOURCE_CHANGED` writer at 0x145297F36.

The time from the cost's line to the refund's line is the frame time from the cost's frame to the refund's frame, plus
the refund's place in its frame, less the cost's place in its frame. With frames of 1/30 s
(`NetServerMaxTickRate=30`, the one frame rate in the client's files) the timer rule gives 6 frames, 0.200 s, and 7
frames, 0.233 s, for six frame times of 0.2 s or less together.

The logged 0.23 to 0.27 s is 7 to 8 frames of 1/30 s, one frame over the rule's 6 to 7. That frame has no source in
the executable or in the Blueprint graphs:

| Rung | Checked |
| --- | --- |
| Export | Sylvie's records with a name from `Spirit` are three Spirit of Heroism effects (1350, 2253, 2277); the Spirit proc has no record |
| Assets | `Hero.SpiritProcRefundResource.Delay` 0.20; `GE_Shared_GainSetByCallerAnyResource` instant |
| Blueprint | the call in the cost's own frame; no delay node in `GA_Mosse_Passive_SpiritProcHandler` or `HeroUtils_ModifyResourceDelayed` |
| Binary | `DelayEffectApplication`, its handler, the timer manager, the log time |

The server's frame length is the server's own setting and is in no file of the client.

## Spirit points from healing and from a death

`SpiritPoints` has these writers in the game data of Sylvie and of the shared systems:

| Writer | Event | Amount |
| --- | --- | --- |
| Regeneration, native 0x145309990 | each `SpiritRegenPeriod` | `SpiritRegenRate x scale x 100` |
| Revive, native 0x14530B180 | a revive | `SpiritPoints x OnReviveSpiritPointRetainFactor` |
| `GA_Shared_Passive_SpiritMechanic` | damage a party member deals to a creature | `SpiritPointValue x min(MaxHealth, damage) / MaxHealth x 0.25` |
| `GA_Mosse_Passive_SpiritProcHandler`, offset 629 | Sylvie's Spirit proc | `Mosse.SpiritProc.ResourceRefund.FlatSpiritPointGain`, 1.0 |
| `GA_Trait_Passive_WeaponAndSpiritPoints`, offsets 1027 to 1611 | a committed `AbilityType.Weapon` ability with `WeaponAbilityCooldown` above 0 | `WeaponAbilityCooldown / Spirit Gain Cooldown Divider x Spirit Gain Cooldown Multiplier` |
| `GA_DungeonModifier_MeteorRain`, offsets 555 to 645 | the dungeon modifier's meteor miss | `MeteorMissSpiritPointGain` |
| `GE_Shared_SpiritAbility_Cost`, `GE_Mosse_SharedHealthBuff_Cost` | a Spirit ability's cost | `GEC_Shared_SpiritAbility_CostCalculation`'s magnitude |

The four Blueprint grants apply `GE_Shared_SpiritPointGain` with `SetByCaller.SpiritPoints`, so each amount is times
`GEC_Shared_SpiritPointGainCalculation`'s bonus, 1 or `Hero.SpiritPointGain.DungeonTimerExpiredMultiplier`.
`HeroUtils_GainSpiritPoints` (`BPL_Hero_Utils`) is the grant of the Spirit proc: a `GE_Shared_SpiritPointGain` spec
from the character to the character (offsets 76 to 292), applied at once.

No writer has healing or a death as its event:

- A hit that kills a creature gives the damage grant of that hit alone, with the damage capped at the creature's
  `MaxHealth`.
- `SpiritGenerationHeal` is raised by `GE_ArmorSetBonus_SpiritBonus` (`Additive`, the row
  `ArmorSetBonus.SpiritBonus.SpiritIncrease`, beside the same amount of `Spirit`) and has no reader.
  `GEC_Shared_SpiritDurationCalculation` names `SpiritGenerationDamage` and `SpiritGenerationHeal` among its captures,
  and `CalculateBaseMagnitude` reads neither.
- `SpiritPointValue` is named by `GE_Shared_NPC_NoSpiritPointValue` and read by `GA_Shared_Passive_SpiritMechanic`.

### The search

The search read 36,381 of the build's 48,590 packages: every package outside the other heroes' folders and names,
`/Game/Abilities/Heroes/Shared` and `/Game/Abilities/Heroes/Mosse` included. A package matched for an import of a
public export of `GE_Shared_SpiritPointGain` (`ImportedPublicExportHashes`), or for one of these names in its name map:
`SetByCaller.SpiritPoints`, `SpiritPoints`, `SpiritPointValue`, `SpiritGenerationHeal`, `SpiritGenerationDamage`,
`HeroUtils_GainSpiritPoints`.

13 packages matched: the eight of the table and of the list above, `GEC_Shared_SpiritPointGainCalculation`,
`GEC_Shared_SpiritDurationCalculation`, `GE_Shared_GainSetByCallerAnyResource` (a `SpiritPoints` modifier of
`SetByCaller.SpiritPoints`, a magnitude `HeroUtils_ModifyResourceDelayed` leaves unset), `GE_Shared_SpiritPointGain`
and `BPL_Hero_Utils`. `GA_DungeonModifier_MeteorRain` is the one match outside `/Game/Abilities`. No creature
Blueprint and no game mode Blueprint is among them.

221 of the packages left out have another hero's name inside a longer word of their path alone. The same search over
them matched none.
