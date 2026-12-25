# Run rewards

Gear rolls of a completed run, their item levels and their rarity weights.

## Tables

`[/Script/fellowship.CRItemStaticDataSubsystem]` in `DefaultGame.ini` names one curve table for each league kind.
`settings.json` has them at `runRewards`, one entry for each kind.

| Field | Row | Content |
| --- | --- | --- |
| `kind` | | `Casual`, `Eternal` or `Pinnacle`, the `kind` of the entry's leagues in `leagues` |
| `table` | | Curve table name |
| `leagues` | | `name`, `tag` and `difficulties` of each league. A difficulty is a curve time |
| `itemLevel` | `Gear.ItemLevel.Low`, `.High`, `.Legendary` | Item level of a gear roll |
| `itemLevelIncrease` | `Gear.ItemLevelIncrease.Low`, `.High` | Item level increase of a casual gear roll |
| `itemLevelCap` | `Gear.ItemLevel.Cap` | Highest item level of a casual gear roll |
| `rarityWeights` | `Gear.Rarity.*` | Weight of each rarity, by its `name` in `rarities` |
| `gearRolls` | | Base `low` and `high` gear rolls of a run, from the shipping binary |
| `gearRollsByLevelType` | | Base gear rolls in place of `gearRolls`, by the dungeon's `levelType` |
| `extraGearRolls` | `ExtraGearRolls` | Low gear rolls added to the base rolls, rounded down |

Each curve has the asset's keys as `points` and its `interpolation`. A field is absent where the table has no row for it.

Every casual league lists difficulty 1 in `leagues`. The casual table is read at `CasualRewardTier`: 1 for Beginner, 2 for
Experienced and 3 for Hardcore. The extractor takes the tier from the league's `Modifiers.Dungeon.Casual.<tier>` tag.

`items.itemTypeStartsDropAtItemLevel` has the first item level each slot's items drop at, by slot name.

## Base gear rolls

The shipping binary of build 27468066 has the droptable generators. Addresses are relative to the image base.

| Routine | Address |
| --- | --- |
| `UCRContractSuccessDroptableGenerator::CreateHeroItemGroups` | `51E5450` |
| Builder of one gear roll group | `51E5800` |
| Eternal droptable | `51EAE90` |
| Pinnacle droptable | `51EB1A0` |
| Casual droptable, one group | `51C0ED0` |
| Casual reward tier | `51C1360` |

`CreateHeroItemGroups` takes the dungeon's `ECRLevelType`, which is `levelType` on a `dungeon` document. It adds these groups
for Eternal and Pinnacle:

| `levelType` | Low rolls | High rolls |
| --- | --- | --- |
| `Dungeon` | 2 | 2 |
| Any other, such as `Adventure` | 1 | 1 |

It then adds one Low roll for each `n` from 1 where `ExtraGearRolls >= n` at the run's difficulty.

A casual run has one Low and one High roll.

`RunRewards.cs` has these counts as constants. Decode the routines again on a new build before relying on them.

## Page

`/tools/run-rewards` has one table for each entry of `runRewards`. Consecutive difficulties with equal rewards share a row.
The Legendary item level is blank where the Legendary weight is 0. The last table has each start level of
`itemTypeStartsDropAtItemLevel` with the first Eternal difficulty whose High item level is at least that level.

## Item level of a roll

Low and High are separate rolls. Each Eternal and Pinnacle roll is this backend expression, with the curve table's name and
then `Low` or `High` in the last two arguments:

```text
fellowshipGenerateRandomDynamicHeroItem(ActiveHero, SessionData.LevelID, int32(SessionData.GameModeParams.DungeonDifficulty), fname("%s"), fname("%s"))
```

Each casual roll is this one, with the increase and then the cap:

```text
fellowshipGenerateCasualHeroItem(ActiveHero, int32(%s), int32(%s))
```

Both functions run on the backend. Their bodies are absent from the client, so the item and rarity selection inside them is
unknown.
