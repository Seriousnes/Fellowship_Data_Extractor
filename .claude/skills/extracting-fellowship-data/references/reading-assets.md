# Reading the assets

## The ladder

A miss on one rung is a reason to go to the next.

| Rung | Where | Answer |
| --- | --- | --- |
| 0. Already extracted? | `output/export-<build>/entities.jsonl` | Whether a document already has the value. The export is the **output** of extraction. It answers "does the export have this entity's cast time", and is silent on the fields `DA_StatCalculationSettings` declares. |
| 1. Schema | `UsmapParser` on `mappings/fellowship-<build>.usmap` | The **complete** input set of a system. `CRDynamicItemSettings` enumerates eight things and there is no ninth. Do this before a search of the asset tree: it tells you when to stop. |
| 2. Config and assets | a reader in `src/FellowshipExtractor/Extraction/` | `ProviderFactory.CreateAsync` mounts the containers, `AssetRegistry.ReadAssets` is the index, and `provider.LoadPackageObject<T>` reads a package. An `.ini` is a container file like any other. Read rows, never file names. |
| 3. Blueprint bytecode | the `blueprints` command, or `UStruct.ScriptBytecode` (`UStruct` is in `CUE4Parse.UE4.Objects.UObject`) | Each function body, every native call in it and that call's arguments. |
| 4. Binary | [reading-the-binary.md](reading-the-binary.md) | The computation inside a native function. |

## Commands

`src/FellowshipExtractor/README.md` lists every option and environment variable, `FELLOWSHIP_BUILD` and `FELLOWSHIP_USMAP` among them. All of these start with
`dotnet run --project src/FellowshipExtractor`.

| Command | Result |
| --- | --- |
| none | The whole export, in `output/`. |
| `-- documents [<type>:<id> ...]` | Each named document as its line of `entities.jsonl` on standard output, or every document with none named. No file is written, and the run's counts go to standard error. |
| `-- --usmap` | Recovers the mappings first, and stops before the export when they come back short. |
| `-- usmap` | Recovers the mappings alone. |
| `-- dump <filter> [count]` | Every export of the matching cooked assets as JSON in `output/dump/`. `count` is 1 unless named. |
| `-- blueprints [filter]` | Every cooked Blueprint as pseudo-code in `blueprints/`. That folder is as old as its last run, so regenerate it before quoting it. |
| `-- dump-all <folder>` | The evidence base for every ability and gameplay effect in the export: property trees, expanded modifier magnitudes, Blueprint bytecode, the constants and tag tables, every curve table, the locres and the config. The folder is outside `output/`. |
| `-- patch-notes` | Each export's patch notes, with no game install. |

`--output <path>`, `--connection-string <value>` (Azure, `ConnectionStrings__icons`) and `--bucket <name>` (S3,
`S3__Bucket`) name where the export goes. A remote store replaces `output/` unless `--output` is named too.

A fact outside those dumps needs a reader of its own. `CsvTables.ReadTags` and `CsvTables.ReadConstants` parse the CSV
tables in memory.

## The build

Fellowship (Chief Rebel AB) is an Unreal Engine 5 **source fork**, build string `++depot+release-source-CL-112206`,
in the Steam library folder that holds the game's `appmanifest_*.acf`, under `steamapps/common/Fellowship`. The extractor is .NET 10 with CUE4Parse and
System.Text.Json. CUE4Parse has Newtonsoft converters alone, so `src/FellowshipExtractor/Dump/UeJson.cs` writes the
dump's JSON by hand.

| Fact | Value |
| --- | --- |
| IoStore TOC version | 8, flags `Compressed \| Indexed`, not encrypted |
| Pak version | 11, unencrypted index, **Oodle** compression |
| AES key | None needed |
| Mounted files | 94,598 (57,501 from `.utoc`/`.ucas`, 37,097 from `.pak`) |
| Cooked assets | 55,433 |
| Native script objects | 49,682 (from `global.utoc`) |
| Anti-cheat | EasyAntiCheat EOS, kernel driver, installed as a service |

Every count in these references is from the build it was first read on. Count again before quoting one for a newer
build.

- `EGame` is `GAME_UE5_5`, and is a **guess**. A source fork has no stock `++UE5+Release-5.x` string, so a byte scan
  for one correctly finds nothing. A foreign usmap extracts correct values under 5.5. `FELLOWSHIP_UE_VERSION` (`5.6`,
  `GAME_UE5_6`) overrides it.
- The game links Oodle statically, so the install has no `oo2core` DLL. `ProviderFactory` downloads one on the first
  run. `DownloadOodleDllAsync` takes its path by `ref`.
- **Mount case-insensitively and call `LoadVirtualPaths()`.** Both fail silently. The asset registry has `Items/Mounts`
  where the container has `Items/mounts`, and GameFeature plugin content is addressed by its own root
  (`/ForestMeadow/...`). Without both, `TryLoadPackage` returns false for whole regions of the build.
- Two lightmap `.ubulk` files exceed 2 GB and overflow CUE4Parse's single-array read. Report them and continue.

## What the config states

`[/Script/fellowship.CRItemSettings]` in `DefaultGame.ini` has `StatPoolCalculation`, `ItemLevelsPerUpgrade`,
`MaxItemLevel`, the tempering **cost** mods, `GemSocketPowerMultipliers`, `ItemGemPowers` and, from build 24952830, all
fourteen fields of `HeroItemPowerPotentialSettings`. `ItemSettings.cs` reads that section. `ConfigIni.cs` is the
paren-depth-aware literal parser it needs: `ScorePerGemType=((Tier1, 20),…)` is inside the
`HeroItemPowerPotentialSettings=(…)` struct, and a split on commas breaks it. Map keys are enum **member names**, checked
against the usmap enum tables (`ECRGemTier`, `ECRGemSocketTier`, `ECRHeroItemType`).

`[/Script/fellowship.CRItemStaticDataSubsystem]` names `DT_SlotWeights`, `DT_AttributeProperties`, `DT_HeroItems` and the
drop curves. `DynamicLootSystem.ini` names the loot plugin's seven assets.

**Re-test a "no `.ini` sets it" claim against the current build.** For 24736527 the fourteen
`HeroItemPowerPotentialSettings` fields were compiled-in defaults. The `DefaultGame.ini` of 24952830 writes all fourteen,
under a byte-identical schema, so only reading the config again showed the change.

## Reads that fail silently

- **An omitted asset field is a live C++ constructor default.** `DA_StatCalculationSettings` has three of eight fields for
  each block. The rest are: `PrimaryWeight` 0.25, `SecondaryWeight` 0.3, `StaminaWeight` 0.5, `PrimaryMultiplier` 0.7,
  `WeightMultiplier` 0.15, `StaminaMultiplierItemLevelThreshold` 315, and `SecondaryMultiplier` 0.6 on the base block and
  1.5 on the fixed block. `SecondaryBaseMultiplier` is 72 and `PrimaryDivisible` 15 the same way. They are in
  `src/Fellowship.SDK/Calculations/StatRows.cs` because no game file states them, except the threshold:
  `StatRows.StaminaThreshold` reads it from the lowest `TemperStaminaMultiplierAtItemLevel` step in
  `[/Script/fellowship.CRItemSettings]`, the same 315.
- **A property walk yields container elements as well as descending through them.** An array of asset references has
  nothing underneath it, so a walk that only recurses emits no entry for it, and a filter on `LegendaryStats[` matches
  nothing.
- **`FGameplayTag` read from mappings is a plain holder with a `TagName` property**, so `ToString()` gives the wrapper.
  Unwrap `FScriptStruct`, then look for `TagName`. On map keys the miss yields zero matches. `FGameplayTagContainer`
  arrives natively, with a `GameplayTags` array.
- **A curve handle whose `CurveTable` is unset is a bare `RowName`.** Unversioned properties omit a field at its default.
  Requiring both fields drops every binding that reaches its number through a `RegistryType`: `CooldownDuration` and
  `PaddingCooldownDuration` on every ability. Recognise the handle by the `Curve` field it is in as well.
- **Table rows are outside `Properties`.** `UDataTable` and `UCurveTable` keep them in a
  `Dictionary<FName, FStructFallback>`. A walk of `Properties` alone yields the table's config flags and zero rows.
- **A Blueprint function can have the right name, be wired through config, and never be called.**
  `HeroItemStatCalculation`'s `CalcPrimaryStatPoolFromItemLevel` is wired in `CRItemSettings.StatPoolCalculation`, and the
  magnitude path calls two natives. Index the Blueprint functions before believing one. A number no Blueprint function
  computes is native.
- **Set `FELLOWSHIP_LOG` to find the cause of an empty read.** CUE4Parse logs the reason through Serilog, and
  `ReadFailureLog` then writes it to standard error. It turned "the table has no rows" into
  `Failed to read FPropertyTagType StructProperty<SlateBrush> UIIconTexture`, the broken schema.

## Evidence

| Evidence | Strength |
| --- | --- |
| Values match an independent producer on the same input | Strong |
| Counts reconcile end to end | Strong |
| A derived number matches an unrelated source | Strong |
| Output looks plausible | None |
| Parser threw no exception | None |

- `CanDeserialize` checks that a mappings container is present. Any syntactically valid usmap moves it from 0/302 to
  302/302.
- The **differential test**: dump one Fellowship asset twice, with another UE5 title's published usmap as a fixture and
  with the generated one. Values from the fixture alone mean the fault is the generated schema, with engine version and
  read path eliminated.
- Counts that reconcile: 13,156 constants rows in and out, and 13,087 tag source lines for 13,088 records.
- **Only the printed total is on a screenshot.** Annotations are reconstructions: two readings recorded as "declared plus
  one roll" were declared plus two, and one recorded with a roll had none. The recovered formula gives the split.
