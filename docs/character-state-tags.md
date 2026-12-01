# Character state tags

The `CharacterContext` tags of a character, behind the low health test of Sylvie's Adrenaline Rush - II
(GA_GemBonus_HastePercentageBonusWhenTargettingUnhealthyTargetMedium, effect 1940). Every address is of build 26320967.

## The routine

`CRCharacterBase::Tick(DeltaSeconds)` is 0x1452F3F10 (vtable +0x500). The hero's `Tick` (0x145318D60) calls it at
0x14531972D. It sets the state tags once a frame, for a character with the Authority or the AutonomousProxy role
(0x1452F40B7 to 0x1452F40C0). A character with `ActorTypeTags.NonInteractive` (tag global 0x14A3CA6C0) leaves the
routine at 0x1452F3F3F.

Each state has one byte on the character with its last value. The routine computes the state, and for a changed state
it adds or removes the tag.

| State byte | Tag | Tag global | State |
| --- | --- | --- | --- |
| +0x921 | `CharacterContext.InCombat` | 0x14A3CA108 | virtual +0xB08 (0x1452F40DD) |
| +0x922 | `CharacterContext.Moving` | 0x14A3CA110 | a velocity component above 0.0001 (0x1452F41E6 to 0x1452F422A) |
| +0x924 | `CharacterContext.Dead` | 0x14A3CA128 | alive getter (vtable +0xA10) false (0x1452F43B3) |
| +0x925 | `CharacterContext.LowHealth` | 0x14A3CA138 | `Health <= MaxHealth x LowHealthFractionTheshold` |
| +0x926 | `CharacterContext.Healthy` | 0x14A3CA140 | `Health >= MaxHealth x HealthyFractionTheshold` |
| +0x927 | `CharacterContext.AboveHalfHealth` | 0x14A3CA148 | `Health >= MaxHealth x 0.5` (constant 0x147C1D180) |

```
LowHealth:                                               # 0x1452F448F to 0x1452F4594
    Health = virtual +0xA18                              # 0x1452F4498; 0x1452EC370, current value of set +0x58
    MaxHealth = virtual +0xA38                           # 0x1452F44A7; 0x1452EC9A0, current value of set +0x38
    low = MaxHealth x LowHealthFractionTheshold >= Health            # mulss 0x1452F44AD, comiss 0x1452F44BC, setae 0x1452F44BF
    if low and the state byte is false: tag added                    # 0x1452F44CC to 0x1452F44D8, 0x1452F5460
    if the state byte is true and low is false: tag removed          # 0x1452F4508 to 0x1452F4589
    state byte = low                                                 # 0x1452F4594
```

- A character with `Health` equal to `MaxHealth x LowHealthFractionTheshold` has the tag.
- The tag helper (0x1452F5460) changes the count of the tag in the character's ability system component (+0xF20) by 1,
  and under authority the replicated tag containers too.
- `LowHealthFractionTheshold` is character +0xCFC (record 0x148B4B328) and `HealthyFractionTheshold` is +0xD00. The
  `CRCharacterBase` constructor (0x1452E18C0) stores neither. `fellowship/Config/DefaultGame.ini` has
  `LowHealthFractionTheshold=0.3` and `HealthyFractionTheshold=0.8` under `[/Script/fellowship.CRCharacterBase]`. The
  class default objects of BP_Hero_Mosse and of its parent BP_PlayerCharacter set neither.

## The tag at a combat event

The tag global has two readers in code: this routine (0x1452F44CC, 0x1452F4513) and one constructor (0x14510EA4C).
The Health change routine (0x1450C4DB0), the health change notification (0x1450E3600) and the combat event sender
(0x1452E4900) have no reference to it. A character's `CharacterContext.LowHealth` at a combat event is therefore
the state of its last `Tick`, and a Health change moves the tag in the character's next `Tick`.

`UWorld::Tick` (0x143B79680) runs tick groups 0 to 4 (0x143B79F7E to 0x143B7A014), then the timer manager
(0x143B7A097), then tick groups 5 and 6. A hit or a heal from a timer (a cast's end, a periodic tick, a delay) in a
frame is after the target's `Tick` of that frame. The event of such a hit or heal has the target's tag for its Health
before every timer hit and heal of that frame.

The server's frame rate is in `docs/mana-regen-tick.md`: `NetServerMaxTickRate=30`.
