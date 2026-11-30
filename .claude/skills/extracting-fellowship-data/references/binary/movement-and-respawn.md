# Binary addresses: movement, timers, respawn and death

## Leap, spawned actor, timer and tick interval

Decoded against **26320967**, the AI leap, the spawned actor, the Blueprint timer and the actor tick interval,
written up in `docs/leaps-timers-respawn.md`:

| What | Where |
| --- | --- |
| `CRAbilityTask_AILeapTo`: vtable, constructor (`LeapTime` +0x150 default 1.5), size 0x158 | 0x148A97650, 0x14510DF20, `StaticClass` 0x144EFD800 |
| `AILeapToLocation`, `AILeapToTarget`: exec thunks, factories, parameter records | 0x144EFE0D0, 0x144EFE340; **0x14510EB10**, 0x14510EC70; 0x148A96DF0, 0x148A970B0 |
| Task fields: delegates `OnActivate` +0x80 to `OnNoPath` +0xD0, `OwningAICharacter` +0xE0, `GoalLocation` +0xE8, `MaxHeight` +0x100, `Timeout` +0x104, `AcceptanceRadius` +0x108, curve +0x110, curve end time +0x128, start time +0x130 | records from 0x148A97360 |
| `Activate` (vtable +0x2C8): start time, arc, timeout timer | **0x14510F4A0**; arc 0x145110650, launch velocity 0x1439CCB40, path to curve 0x14524FFF0, timeout handler 0x145115080 |
| `FindGroundLocationAt`, called by both leap factories with 500; exec thunk 0x144F66AF0 | 0x14522EF60 |
| `TickTask` (vtable +0x2D8): position at `clamp(elapsed / LeapTime, 0, 1)`, `OnArrived` at `LeapTime - elapsed <= 0` | **0x145117E30**; `subss` 0x145117FAB, broadcast 0x145117FD3 |
| `UWorld::TimeSeconds` +0x6B8, read by `GameplayStatics::GetTimeSeconds` | 0x1439DC5F4 |
| `CRAbilityTask_SpawnActorFromAbility`: factory, `BeginSpawningActor`, `FinishSpawningActor` | 0x14512BF10, 0x1451267D0, **0x145127440**; exec thunks 0x144F252A0, 0x144F249F0, 0x144F24C30 |
| `FinishSpawningActor`: `FinishSpawning`, `EndTask`, `Success` (task +0x80); `DidNotSpawn` is +0x90 | 0x145127477, 0x14512748A, 0x1451274A2 |
| Spawn refusal for an owner failing `DestroyConditions` (task +0xB0) | 0x145143C50 |
| `K2_SetTimerDelegate`: exec thunk, native, variance roll, `FirstDelay = Time + InitialStartDelay` | 0x143AFFB80, **0x143ABCF70**, 0x143ABD02B to 0x143ABD060, 0x143ABD16C |
| `FTimerManager::SetTimer` with a parameter struct (loop +0, once per frame +1, `FirstDelay` +4), and the overload building it | **0x144042D80**, 0x1440430A0; `FirstDelay < 0` takes the rate 0x144042F2F |
| Script delegate broadcast, and its wrapper for a delegate with no parameters | 0x1421F7F60, 0x1432D7890 |
| `SetActorTickInterval` exec (writes actor +0x3C), `AActor::SetActorTickEnabled` (vtable +0x490) | 0x1435CD9A0, 0x1435BE680 |
| `FTickFunction::SetTickFunctionEnable`, `FTickTaskLevel::AddTickFunction` (enabled set at level +8) | 0x144055450, 0x144027480 |
| Tick queueing: enabled function with `TickInterval > 0` goes on cooldown; next cooldown `TickInterval - (DeltaSeconds - CumulativeCooldown)` | 0x144051D20; 0x14405202C, 0x144051DCF to 0x144051DF4 |

## Wipe and respawn

Decoded against **26320967**, the wipe and the respawn, behind `settings.json` `respawn` (`GameModeRespawn.cs`) and
written up in `docs/leaps-timers-respawn.md`:

| What | Where |
| --- | --- |
| `CRGameModeBase`: vtable, constructor, `StaticClass`; size 0x438 | 0x148BD4978, 0x14533DF60, 0x144FE6E30 |
| `CRGameModeDungeon`: vtable, constructor, `StaticClass`; size 0x4E8; `OnTeamRespawnedAfterWipe` +0x438 with no broadcast | 0x148BD68A0, 0x14533E140, 0x144FE7050; record 0x148BD2A00 |
| `CRGameModeBase` fields: `RespawnCooldownEffect` +0x3A8, `OnCharacterDeathEvent` +0x3B8, wiped flag +0x3C9, wipe count +0x3CC, actors destroyed on a dungeon reset +0x3D0 | records from 0x148BD30D0 |
| `Tick` (vtable +0x500) runs the wipe check (+0xA38) once `HasMatchStarted` (+0x7B8) | 0x145349320, **0x145349640** |
| Wipe virtual (+0xA30): empty in the base, wipe count to the backend component in the dungeon game mode | 0x1453465D0 |
| Reset after a wipe: dungeon reset actors, dead AI characters' `AbilityLogic.ActivatableWhileDead` abilities, AI characters with +0xDE8 | 0x145347CC0, 0x145154DE0 |
| `CRFellowshipPlayerController`: vtable; `ServerRequestRespawn` (+0x1028) | 0x148D05A10, **0x14532E770** |
| Respawn: restart at a player start (+0x898) or in place (+0x8A0), `RespawnCooldownEffect` application, flag clear | **0x145347EA0**; 0x14534812A to 0x14534822A, 0x14534827C |
| `Cooldown.Respawn`, `ActorTypeTags.Boss`, `AbilityLogic.ActivatableWhileDead` tag globals | 0x14A3CA740, 0x14A3CA6B8, 0x14A3CA0D0 |
| `CRGameStateBossComponent.CurrentBossFightIndex` +0xD8: `IsInAnyBossFight`, setter | 0x1453450D0, 0x145348BA0 |
| `CRGameModeBossComponent`: boss fight end (index, completed), its two callers for a completed and a reset fight | **0x145337AC0**; 0x14533A4E0, 0x14533BF00 |
| `CRAICharacter::OnAllThreatLost`: a boss ends its boss fight, any other character resets | 0x145156CD0; reset 0x145155700; `GetBossFightIndex` 0x145155890 |
| `HasMatchEnded` (game mode vtable +0x7C0), `HasMatchStarted` (+0x7B8) | 0x1439BBF40, 0x1439BBF90 |
| Class names by `StaticClass`: `CRFellowshipCharacter`, `CRAICharacter`, `CRCharacterBase`, `CRGameStateBase`, `CRGameStateBossComponent`, `CRGameModeBossComponent` | 0x14509CBB0, 0x144F3A240, 0x144F86210, 0x144FF69E0, 0x144FF90C0, 0x144FE74C0 |

## Movement, tick and event tasks

Decoded against **26320967**, the movement, tick and combat event tasks and the NPC walk speed, written up in
`docs/movement-tick-and-event-tasks.md`:

| What | Where |
| --- | --- |
| `AbilityTask_FellowshipMoveTo` natives `FellowshipMoveTo`, `FellowshipMoveToLocation`, `FollowActor`; exec thunks 0x144EFFAB0, 0x144EFFD20, 0x144EFFFA0; parameter records 0x148A998D0, 0x148A99B90, 0x148A99E30 | **0x145111AC0**, **0x145111BA0**, **0x145112AE0** |
| Task fields: `Goal` actor +0xE8, location +0xF0, flags +0x108 (`DisableCollision` 1, actor goal 2, follow 4, `CancelIfTargetDies` 8, `AllowPartialPaths` 0x10), `ProximityTolerance` +0x10C, `Timeout` +0x110, request id +0x114, `Controller` +0x118 | static class 0x144EFF0E0, size 0x120, constructor 0x144EFF340, vtable 0x148A9A790 |
| `GetInteractionRadius` of a `CRInteractable` goal added to `ProximityTolerance` | 0x145019620, `addss` 0x145112B4C |
| `Activate`: arrival within `ProximityTolerance` in 2D, timer of `Timeout` for `OnTimeout` | **0x14510F060**; `comisd` 0x14510F21C, timer 0x14510F3CF, handler 0x145115040 |
| Move start: `FindPathSync`, `OnNoPath` for a result other than Success (3), `RequestMove` | **0x145110BE0**; 0x1443D3B40, `cmp` 0x145110E74, 0x145110F63 |
| Request finished: nothing for the follow flag, Success to `OnArrived`, InvalidPath to `OnNoPath` | 0x145114AB0 |
| `TickTask`: dead goal to `OnNoPath`, follow move restart at `ProximityTolerance + 20` | **0x145117C60**; `test` 0x145117CA8, `addss` 0x145117DA3 |
| `FTimerManager::SetTimer` wrapper over 0x144042D80 | 0x1440430A0 |
| `CRAICharacter` combined move speed (vtable 0x148AEB930 +0xA50): `MoveSpeed` (set +0x168) x `GlobalNPCBaseMoveSpeed` (globals +0x310) x `PassiveMoveSpeed` (+0x178) x character +0xEB0 | **0x145155D80** |
| `MaxWalkSpeed` (movement +0x268) written from the virtual; character +0xEB0 default 1.0 and its setter | 0x1452ED990; 0x145152975, 0x14515A7B0 |
| Engine `AbilityTask_MoveToLocation::MoveToLocation` exec thunk, factory inlined: `max(Duration, 0.001)` to +0xD0, end time +0xD8 | 0x144A3BDE0; `maxss` 0x144A3C1C0, `addss` 0x144A3C200 |
| Its `TickTask`, vtable 0x1489758E0 +0x2D8 | 0x144A26EA0, `comiss` 0x144A26F62 |
| `CRAbilityTask_TickAsync::TickAsync`, exec thunk 0x144F02F50, parameter records 0x148A9EE80: `TickInterval` +0xB0, `TotalTime` +0xB4, `TickAtStart` +0xB8 | **0x145122B00**, vtable 0x148A9F6C8 |
| Its `Activate`: looping timer of `TickInterval`, timer of `TotalTime + 0.05` | 0x14511CE40; 0x14511D023, `addss` 0x14511D0F4, 0x14511D25C |
| Its tick handler, finish handler and `ExternalCancel` | 0x145120A50, 0x14511F3D0, 0x14511E670 |
| `CRAbilityTask_WaitForCombatEvents::WaitForCombatEvents` and `WaitForCombatEventsWithParams`, exec thunk 0x144F284A0, parameter records 0x148AD0E20 | **0x14512EDD0**, 0x14512EEA0, vtable 0x148AD2680 |
| Task fields: `EventTags` +0x90, `OnlyFromCurrentLife` +0xC8, external target flag +0xC9, `OnlyTriggerOnce` +0xCA, `OnlyMatchExact` +0xCB, `AssetTagsRequirements` +0xD0, `OptionalExternalTarget` +0x158 | factory stores 0x14512EE44 to 0x14512EE5A |
| Its `Activate` and event handler | 0x1451260E0, **0x1451275B0** |
| An ability task's vtable: `Activate` +0x2C8, `TickTask` +0x2D8, `ExternalCancel` +0x2E8, `OnDestroy` +0x308 | e.g. `CRAbilityTask_AILeapTo` 0x148A97650: 0x14510F4A0, 0x145117E30 |

## Death and alive state

Decoded against **26320967**, the death of a character and the alive state of a target query, written up in
`docs/effect-stacks.md`:

| What | Where |
| --- | --- |
| Death routine of a character, authority alone: dead flag (+0x92D), virtual +0xAB8, removal of the `EffectLogic.RemoveOnDeath` effects | **0x1452ED190**; 0x1452ED233, 0x1452ED25A, 0x1452ED326 |
| `EffectLogic.RemoveOnDeath` tag global; removal of the active effects with a tag | 0x14A3C9EE0; 0x144A208D0 |
| `CRAICharacter` vtable 0x148AEB930: alive getter +0xA10, death state handler +0xAB8 | 0x144F3AC00, 0x145157A20 |
| Death state handler of the base class: bit 0 of the character's flags in the targeting registry (handle at character +0xA82) | **0x1452F0BD0**; flag write 0x145534A50 |
| Filter context of a target query: the four state bytes of the state filter (+8 to +0xB) as bits 1, 2, 4 and 8, required for 1 and forbidden for 0 | **0x1450C9260**; 0x1450C9402 to 0x1450C9474 |
| List walk's flag test: required bits (context +0), forbidden bits (context +4), entry flags (+0x30 of a 0x38 byte entry) | 0x1455346E0 to 0x1455346F2 |

## Character state tags

Decoded against **26320967**, the state tags of a character, written up in `docs/character-state-tags.md`:

| What | Where |
| --- | --- |
| `CRCharacterBase::Tick` (vtable +0x500), called by the hero's `Tick` (0x145318D60) | **0x1452F3F10**; call 0x14531972D |
| State bytes +0x921 to +0x928 and their tags: `CharacterContext.InCombat` 0x14A3CA108, `.Moving` 0x14A3CA110, `.Dead` 0x14A3CA128, `.LowHealth` 0x14A3CA138, `.Healthy` 0x14A3CA140, `.AboveHalfHealth` 0x14A3CA148 | registrations 0x140FA82A0, 0x140FA87E0, 0x140FA7EE0, 0x140FA85A0, 0x140FA8120, 0x140FA7E20 |
| `LowHealth`: `MaxHealth x LowHealthFractionTheshold >= Health` | 0x1452F4498 to 0x1452F44BF; `mulss` 0x1452F44AD, `comiss` 0x1452F44BC, `setae` 0x1452F44BF |
| `Healthy`: `Health >= MaxHealth x HealthyFractionTheshold`; `AboveHalfHealth`: `Health >= MaxHealth x 0.5` | 0x1452F45AC to 0x1452F45BE; 0x1452F46AB to 0x1452F46BD |
| `LowHealthFractionTheshold` character +0xCFC, `HealthyFractionTheshold` +0xD00; config values 0.3 and 0.8 | record 0x148B4B328; `DefaultGame.ini` `[/Script/fellowship.CRCharacterBase]` |
| Tag helper: count of the tag in the component's map (+0xF20) changed by 1 | 0x1452F5460 |
| `ActorTypeTags.NonInteractive` tag global; a character with it leaves the routine | 0x14A3CA6C0; 0x1452F3F3F |
