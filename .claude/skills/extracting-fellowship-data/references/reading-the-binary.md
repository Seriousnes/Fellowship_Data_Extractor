# Reading the shipping binary

**Static parsing only. Never launch the game, attach a debugger, or go near EasyAntiCheat.**

The binary is `<install>/fellowship/Binaries/Win64/fellowship-Win64-Shipping.exe` (`ExtractorOptions.ShippingExe`):
about 178 MB, stripped of symbols, one monolithic image.

Blueprint bytecode shows a native call and its arguments and out-parameters. The native body is machine code here. For
example, `GA_Rime_ChanneledBeamSingleDamage` reaches its tick period through
`CrGetChannelDataForTooltip(Source, ChannelingData, class, HitEffectRef, out MinTickDamage, out MaxTickDamage, out Duration, out TickPeriod, out NumTicksIncludingPartialFraction)`
and returns the `TickPeriod` it filled.

## Harness

`src/FellowshipExtractor/Usmap/PeImage.cs` maps sections and virtual addresses, and `ReflectionScanner.cs` walks property
registration records. A harness is those two and `#:package Iced@1.21.0` in a file-based app in the scratchpad, with
`#:property TargetFramework=net10.0`. It does two things: disassemble at an address, and find cross references to an
address.

## Anchor chain

1. The UTF-16 literal in `.rdata`.
2. The `lea` referencing it, inside an `FName` constructor stub.
3. The sole reader of that `FName` global.
4. That thunk's callers. This is the routine that resolved the function by name.

For a field, take the offset from the reflection record and search for loads at that displacement.

## Addresses already decoded

[binary/](binary/) has them by subject, each under the build it was decoded against, and `docs/` explains many of them.
The executable changes between builds (24952830 changed it from 24736527), so re-anchor an address from its name literal
before using it on another build.

## Enums

**Resolve an ordinal through the struct that has it.** `CRHeroItemDynamicSlot.SlotType` is `ECRHeroItemDynamicSlotType`.
`CRDynamicHeroItemSlotDefinition.SlotType` is `ECRDynamicHeroItemSlotType`, whose members are entirely different.

## Stop fitting when

- Every input the schema enumerates is read and a residual remains. The residual is code.
- The runtime struct has the inputs and no output. `CRHeroItemInstance` has level, rarity, `TimesUpgraded` and slots and no
  magnitudes, so the client computes the printed number.

## Delegating

Anchors are independent, so this work runs in parallel. One agent builds the harness while others follow one anchor each.
Tell each that a dead end is an acceptable answer, and that a formula guessed from printed numbers corrupts the evidence.
Then verify with separate agents: one refutes the conclusion, and one decodes every cited address again. On the item
formula the first found a gate the synthesis missed and the second a double rounding in the port.

## Red flags

"One more screenshot would settle it." "It fits every reading I have." "That field is absent, so it is zero." "The function
is named for exactly this." "It is native, so it is unreachable."

Each one means: go back to the config and assets, and with the schema exhausted, disassemble.
