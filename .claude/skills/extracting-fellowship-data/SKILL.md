---
name: extracting-fellowship-data
description: Use for any question or work on Fellowship (Chief Rebel) game data - looking up, checking or extracting items, stats, abilities, effects, talents, mounts, tooltips, icons, tags or constants, whether in the extractor repo or a SimFell session that only reads the data. Also for a tooltip number that is wrong, missing or "not in the build", a value in no data table, reconstructing tooltip values or game formulas from screenshots (tempering, power potential, procs, cooldowns, damage), deciding where a fact lives, reading cooked containers, Blueprint bytecode or the shipping binary, and generating or debugging .usmap mappings.
---

# Extracting Fellowship data

## The rule

A value is absent from the build only after both of these:

1. `dotnet run tools/trace.cs -- <type> <id>` has run. It prints where each of the entity's description tokens gets
   its value.
2. Every candidate it prints has been followed to its end, down the ladder in
   [references/reading-assets.md](references/reading-assets.md), the shipping binary included.

A turn that changes extraction ends with this check passing:

```
dotnet run tools/check-not-in-the-build.cs
```

| Exit | Meaning | Next |
| --- | --- | --- |
| 0 | Pass | The turn can end. |
| 1 | New `not in the build` text, with each page and line listed. An exit 1 with no list is a launch failure: handle it as 2. | Trace each one, fix its reader, run the export and the check again. |
| 2 | The check could not run. | Fix the cause in its error and run it again. |

Claude resolves a failing check without the user. The codex writes `not in the build` while rendering, and the export
never contains the text, so a search of `entities.jsonl` misses it.

## Safety

**Static parsing only. Never launch the game, attach a debugger, or go near EasyAntiCheat.** Extraction reads files.
Never inject into the process, disable EAC, or help route around it. A usmap obtained by injection is the user's
decision on their machine and their risk. The static generator in [references/usmap.md](references/usmap.md) replaces
it.

## Paths

- A link in this skill is relative to the file that has it.
- `src/`, `tools/`, `output/`, `mappings/` and `docs/` are relative to the root of an extractor checkout:
  the main checkout of the Fellowship_Data_Extractor repository, or a worktree of it, named `Fellowship_Data_Extractor.<branch>`
  beside it.
- Every command runs from that root. A SimFell session runs it in the checkout its prompt names, or in the main
  checkout.

## Reading the data

A session that only consumes the data, such as SimFell, needs this section and the routes its question matches.

- The export is `output/export-<build>/entities.jsonl`, one JSON document for each line, keyed by `$type` and `id`.
  `settings.json` beside it has the game-wide rules. The current build is the highest `output/export-*` folder with
  both files.
- The `fellowship-codex` MCP tools read the main checkout's export: `list_types`, then `find_entity`, then
  `get_entity`.
- `dotnet run tools/entity.cs -- <type>:<id> [<type>:<id> ...]` prints each named document as indented JSON.
  `--field <name>` prints the named fields alone. `dotnet run tools/entity.cs -- find <name prefix>` lists the type, id
  and name of each match.
- `dotnet run tools/hero-record.cs -- <Hero> find <name prefix>` lists one hero's records.
  `dotnet run tools/hero-record.cs -- <Hero> <type> <id> [field ...]` prints one record's fields.
- `dotnet run tools/compare-builds.cs -- [older] [newer]` lists the types, fields and settings gained and lost between
  two builds, the two highest by default. It exits 1 on a loss.
- `patch-notes.jsonl` in an export folder has each entity's changes from the build before it.
- An id repeats across types, so an id without its type is ambiguous.
- A fact the export lacks is a reason to go down the ladder. The fact belongs on the entity's document, and the
  repository's `CLAUDE.md` makes extracting it a standing approval.

## Changing the extractor

A change to a reader follows these steps:

1. Trace the entity: `dotnet run --artifacts-path <temp folder> tools/trace.cs -- <type> <id> [<id> ...]`. One run
   takes several ids, and `asset` and `refs` take several names. A run for each id mounts the game again.
2. Run the readers with no file written:
   `dotnet run --project src/FellowshipExtractor -- documents <type>:<id> [<type>:<id> ...] > <file>`. The file has
   each named document as its line of `entities.jsonl`, and `tools/entity.cs --export <file>` prints it. The run
   resolves every tag, as the export does, and writes no texture, patch note or document file.
3. Run the export: `dotnet run --project src/FellowshipExtractor`.
4. List each document and field the export changed: `dotnet run tools/diff-export.cs`. It compares `entities.jsonl`
   with the committed one. Each changed document outside the task is a value to verify and to name in the commit
   message, or a fault.
5. Run `dotnet run tools/check-not-in-the-build.cs`, then `dotnet test src/FellowshipExtractor.slnx`.

The code is in these places:

- `src/FellowshipExtractor/Extraction/`: the readers. `EntityResolver.cs` resolves a tag to `Entity` records,
  `ExportRun.cs` has the order of a run, `ModifierIndex.cs` and `ChangeIndex.cs` have the talent rows and the changes,
  and `DocumentProjection.cs` projects an `Entity` to its document.
- `src/Fellowship.SDK/Models/Entity.cs`: the `Entity` record the readers fill.
- `src/Fellowship.SDK/Documents/`: the document classes of `entities.jsonl`.
- `src/Fellowship.SDK/Records/` and `src/Fellowship.Codex/Models/RecordProjection.cs`: the records of the codex API,
  and their projection from a document.
- `src/FellowshipExtractor.Tests/`: the tests. They read the checked-out export through `Export.Loaded`.
- Blueprint bytecode: `UStruct` is in the `CUE4Parse.UE4.Objects.UObject` namespace. `KismetExpression` and the `EX_`
  classes are in `CUE4Parse.UE4.Kismet`.

## Two principles

- **A parser that raises no exception has told you nothing.** A wrong schema yields empty objects or plausible values
  with no error. Verify values.
- **A number fitted to observed values is no answer.** The answer is the value the data or the code gives. Three
  mistakes once cancelled to within 1 per cent on ratings, and the fit cost a session. The answer was four instructions
  in the binary.

## Routes

Read the files the task needs.

| Task | File |
| --- | --- |
| Find where a fact lives, inspect a cooked asset, read config, debug an empty read, judge evidence | [references/reading-assets.md](references/reading-assets.md) |
| Containers and tags; hero, item, augmentation, talent and ability layout; costs, charges, gates, effect references | [references/data-model.md](references/data-model.md) |
| A `{token}`, a coefficient, a damage band, Expertise, a Blueprint text function | [references/description-tokens.md](references/description-tokens.md) |
| Change a document's fields or check an export for loss | [references/export-contract.md](references/export-contract.md) |
| Worked examples of a token traced to its value | [references/worked-examples.md](references/worked-examples.md) |
| Generate or debug `.usmap` mappings | [references/usmap.md](references/usmap.md) |
| Disassemble the shipping binary, re-anchor an address, recover a native formula | [references/reading-the-binary.md](references/reading-the-binary.md) |

Agents: `fellowship-value-tracer` finds the source of one missing value. `fellowship-value-verifier` derives changed values
again from the assets: give it the entity, field and value alone.

Native routines already decoded, with their addresses. Grep `references/binary/` for the routine, tag or field first.

| Subject | File |
| --- | --- |
| Item stat magnitude, tempering, armor rounding, power potential, Power Score, slot enums | [references/binary/items-and-stats.md](references/binary/items-and-stats.md) |
| Cost tags, proc rolls, cooldowns, charms, activation, casting, channeling, cancel, delay task, ability time rate, hero ability commit, possession, combat event sender | [references/binary/abilities.md](references/binary/abilities.md) |
| Effect periods, partial ticks, refresh, applied-effect listeners, duration policy, stacks, visual delay, linked effects, lowest value index, delayed application | [references/binary/effects.md](references/binary/effects.md) |
| Damage and healing formulas, absorption, absorption pool at application, schools, armor, attribute captures, area actor, hero setup and grants | [references/binary/damage.md](references/binary/damage.md) |
| Stagger pool, buckets, cap and log line | [references/binary/stagger.md](references/binary/stagger.md) |
| Multi-target falloff, target selection defaults, hero threat targeting | [references/binary/targeting.md](references/binary/targeting.md) |
| Combat log lines and ids | [references/binary/combat-log.md](references/binary/combat-log.md) |
| Mana regeneration timer, Spirit attributes, resource log line | [references/binary/resources.md](references/binary/resources.md) |
| Leaps, timers, movement, tick and event tasks, wipe, respawn, death, character state tags | [references/binary/movement-and-respawn.md](references/binary/movement-and-respawn.md) |
