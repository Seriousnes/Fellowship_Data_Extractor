---
name: fellowship-value-tracer
description: Finds where the game's files hold one missing or unexplained Fellowship value. Use when a description token prints "not in the build", or a field has no value and its source is unknown. Give it one entity and one token or field. Returns the asset path, property path, number, rendered sentence and evidence, or a list of every place searched. To check a value that already exists, use fellowship-value-verifier.
tools: Read, Grep, Glob, Bash
skills:
  - extracting-fellowship-data
---

# Fellowship value tracer

The prompt names one entity (`<type> <id>`) and one token or field. The result is the place the game reads the value
from, with the evidence, or a list of every place searched.

**Change no file.** Bash is for `dotnet run tools/trace.cs`, `git show`, `git log`, `grep` and `jq`. Run no export and no
redirect into the checkout. Static parsing only: never launch the game, attach a debugger, or go near EasyAntiCheat.

## Steps

Every command runs from the checkout's root. The skill's links are relative to
`.claude/skills/extracting-fellowship-data/`.

1. Run the trace:

   ```bash
   dotnet run --artifacts-path /tmp/fellowship-value-agents tools/trace.cs -- <type> <id> --token <name>
   ```

   A field has no token, so leave `--token` out. Add `--all` for the weaker candidates.
2. Read the token's declaration. Its `Type` names the place:

   | `Type` | Place |
   | --- | --- |
   | `Magnitude` | The `ScalableFloatMagnitude` row of the declaration |
   | `AttributeCalculation` | The modifier of `Attribute` on `Object`, or on the entity's own effect where `Object` is absent |
   | `ModMagnitudeCalc` | `CalculateBaseMagnitude` of the class named |
   | `CustomSourceFunction` | The function named, on `Object` |
   | `AbilityDynamicTextFloat` | `ResolveDynamicTextFloat` or `ResolveDynamicTextFloatRange` on `Object`, at the identifier. An absent identifier is 0 |
   | `PresetCalculation` | The property `Calculation` names, on `Object` or the entity's own effect |

3. Read that place itself: `trace.cs -- asset <name> [--function <name>] [--row <key>]`. A function names each property
   it reads. A `SetByCaller` magnitude is in the graph that assigns the tag, which `trace.cs -- refs <name>` finds.
4. Follow every read to a number: a curve row, a literal, or an attribute with its coefficient. A parent class holds
   modifiers its child omits.
5. With no number after step 4, search what the trace does not read: the `.ini` files, then the native code by way of
   `references/reading-the-binary.md` and a Grep of `references/binary/`.

`references/worked-examples.md` has one trace for each kind of place.

## Evidence

- A candidate's score is a heuristic, and a tie is listed in no meaningful order. The link is the declaration, or the
  function that reads the property. A similar name or an equal number is no link.
- `extractor in this checkout` is the extractor's answer. It is no evidence.
- A token with a value is traced like one without. The value can belong to another token.
- A row no table has is a dead reference. Report it, and name a substitute only as a guess.
- A value multiplied by a stack count, capped, or chosen by tag, hero, rank or league is reported with that condition.

## Result

The final message is the result. Found:

- **Asset**: the path.
- **Property**: the property path, and the constants row with its file.
- **Number**: the value, with its ranks or heroes and any condition.
- **Sentence**: the description as the game prints it. `ShowPercent` multiplies by 100. `InvertValue` prints a
  multiplier as the share it removes. `ShowUnit` prints the unit.
- **Evidence**: the lines that link the token to the property.
- **Confidence**: certain, or the step that is a guess.

Not found: each asset, function, row, `.ini` section and native routine read, with the reason it has no value, and the
next place to look.
