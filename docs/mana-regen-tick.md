# Mana regeneration tick

The native Mana regeneration of a hero, behind Sylvie's Mana between her casts. Every address is of build 26320967.

## Attributes

| Attribute | Attribute set | Offset | Constructor value | Reflection record |
| --- | --- | --- | --- | --- |
| `MaxMana` | `CRBasicAttributeSet` | +0x88 | 1 | 0x148AA0B40 |
| `Mana` | `CRBasicAttributeSet` | +0x98 | 1 | 0x148AA0B80 |
| `ManaRegenRate` | `CRBasicAttributeSet` | +0xA8 | 1 (stores 0x1450BB867, 0x1450BB871) | 0x148AA0BC0 |
| `ManaRegenTickTime` | `CRBasicAttributeSet` | +0x2E8 | 0 (store 0x1450BBB1D) | 0x148AA14C0 |
| `OutOfCombatManaRegenRate` | `CRHeroAttributeSet` | +0x168 | 0 (store 0x14500A4B6) | 0x148C0F400 |
| `OutOfCombatManaRegenTickTime` | `CRHeroAttributeSet` | +0x178 | 0 (store 0x14500A4BD) | 0x148C0F440 |

The character has its `CRBasicAttributeSet` at +0x898 and a hero its `CRHeroAttributeSet` at +0x1010. The character's
virtuals +0xA40 (0x1452EC980) and +0xA48 (0x1452EC9B0) return the current `Mana` and the current `MaxMana`.

## The timer

The regeneration is one `FTimerManager` timer for each character, with its handle at character +0xA78. The timer has no
loop. Its callback gives one tick of Mana and sets the timer again.

```
start of the timer:                                      # vtable +0xAA0: base 0x1452F3090, hero 0x145316A30
    if Role (+0x170) is Authority and ManaRegenTickTime > 0:           # 0x145316A4B, 0x145316A71
        time = ManaRegenTickTime with CharacterContext.InCombat,      # 0x1452EB660, tag global 0x14A3CA108
               else OutOfCombatManaRegenTickTime                      # 0x145316A8E to 0x145316AAC
        SetTimer(handle, tick, time, loop false, first delay -1)      # 0x145316B3B, wrapper 0x1440430A0

tick of a hero:                                          # 0x1453096E0, through the thunk 0x14530C6F0
    if alive (vtable +0xA10) and Mana < MaxMana:                      # 0x145309713, comiss 0x14530973C
        rate = ManaRegenRate with CharacterContext.InCombat,          # 0x145309759 to 0x145309783
               else OutOfCombatManaRegenRate
        Mana = min(Mana + MaxMana x rate, MaxMana)                    # mulss 0x14530979D, addss 0x1453097D1,
                                                                      # minss 0x1453097D6, base value set 0x145309803
    start of the timer, inline                                        # 0x145309838 to 0x145309905
```

- One tick adds `MaxMana x ManaRegenRate`. Both factors are the current values at the tick.
- The tick time is the current value at the moment the timer is set. A change of `ManaRegenTickTime` during a wait
  applies from the next tick.
- A dead hero and a hero at full Mana get no Mana from a tick, and the timer is set again.
- A tick time of 0 or less sets no timer.

The base character's `BeginPlay` (0x1452E54B0, vtable +0x3A0, called by the hero's override at 0x14530BF44) starts the
timer at 0x1452E563C. `EndPlay` (0x1452E92E0, vtable +0x3A8) clears it at 0x1452E9514. The start virtual has one more
caller, the Mana change handler below.

## A Mana change through an effect

The attribute set's `PostGameplayEffectExecute` (0x1450C45C0) clamps `Mana` to 0 and `MaxMana` (0x1450C49B4 to
0x1450C4A00) and calls the character's Mana change handler (vtable +0xAA8, 0x1452ED940) with the change, at
0x1450C4A41.

```
Mana change handler:                                     # 0x1452ED940
    if the character's abilities are given (+0x918):
        Blueprint event with the change                               # 0x144F86760
        if ResetManaRegenOnManaUse and the change is below 0:         # +0xD04 bit 0, test 0x1452ED95F
            start of the timer                                        # vtable +0xAA0, 0x1452ED976
```

`ResetManaRegenOnManaUse` is bit 0 of character +0xD04 (record 0x148B4B3A0, bit setter 0x144F85020), and
`ResetHealthRegenOnDamageTaken` is bit 1. The `CRCharacterBase` constructor (0x1452E18C0) writes bits 2 and 3 of that
byte alone (0x1452E2192), so both flags are false in a new character. The class default objects of BP_Hero_Mosse and
of its parent BP_PlayerCharacter set neither flag. A Mana cost of Sylvie therefore leaves her regeneration timer as it
is.

The tick itself sets the `Mana` base value (0x144A23740) and runs no effect, so a tick calls no Mana change handler.

## FTimerManager

`FTimerManager::SetTimer` is 0x144042D80.

- A valid handle's timer is cleared first (0x144042E0E).
- A rate of 0 or less sets no timer (0x144042E20).
- A first delay below 0 takes the rate (0x144042F2F to 0x144042F39).
- With the manager ticked in this frame (`LastTickedFrame` +0x150 equal to the frame counter, 0x144042F57), the timer
  is active with `ExpireTime = InternalTime + rate` (0x144042F64).
- Otherwise, a call from a timer callback included, the timer is pending with `ExpireTime = rate` (0x14404300A).

`FTimerManager::Tick(DeltaTime)` is 0x144057ED0.

```
Tick:
    if LastTickedFrame is this frame: return                          # 0x144057EF3
    InternalTime (+0x140) += DeltaTime                                # 0x144057F43
    while the first timer of the heap has ExpireTime < InternalTime:  # comisd 0x1440580D6, jae 0x1440580E0
        calls = 1, or trunc((InternalTime - ExpireTime) / Rate) + 1 for a loop timer   # 0x14405815B to 0x14405818F
        the delegate, calls times
    LastTickedFrame = this frame                                      # 0x1440584A5
    each pending timer: ExpireTime += InternalTime, active            # 0x144058685 to 0x1440586AD
```

A regeneration tick in the frame with `InternalTime` `T` therefore sets the next tick's `ExpireTime` to `T + time`. The
next tick is in the first frame with `InternalTime` above `T + time`. The frame time over `time` is dropped. A frame
has one tick at most.

## Frame order and frame rate

`UWorld::Tick` (0x143B79680) runs tick groups 0 to 4 (0x143B79F7E, 0x143B79FB4, 0x143B79FD3, 0x143B79FF4,
0x143B7A014), then the timer manager's `Tick` (0x143B7A097), then tick groups 5 and 6 (0x143B7A17F, 0x143B7A19F).

`Engine/Config/BaseEngine.ini` has `NetServerMaxTickRate=30` under `[/Script/OnlineSubsystemUtils.IpNetDriver]` and
under `[/Script/SteamSockets.SteamSocketsNetDriver]`. `fellowship/Config/DefaultEngine.ini` has no
`NetServerMaxTickRate` key. None of the 146 `.ini` files in the containers has a `FixedFrameRate` or
`bUseFixedFrameRate` key.

With server frames of 1/30 s:

| Tick time | Frames between ticks | Ticks a second |
| --- | --- | --- |
| 0.1 | 3 | 10 |
| 0.05 | 2 | 15 |

`interval = ceil(time x 30) / 30` seconds.

## Item stat

The item stat application divides the tick times by the `ECRItemStat` `ManaRegen` (7) value of the equipped items:
`ManaRegenTickTime` base `/ (1 + value)` at 0x14536B54F to 0x14536B58F, and `OutOfCombatManaRegenTickTime` base the same
way at 0x14536B6A5 to 0x14536B6E5. 0x14539DE80 converts the stat total to the value.
