# The data model

Counts are from the build they were first read on. Count again before quoting one for a newer build.

## Layers

**1. Plain text in the containers, no mappings needed.**

- `fellowship/Content/guid/*.csv`: 18 tag tables mapping every name to a network id. The format is a version line, then
  `Name,NetId,Flag`. 13,088 records: 5,787 `ItemID`, 3,261 `GameplayEffect`, 2,307 `GameplayAbility`, then talents, traits,
  encounters and AI characters. One row (`CRCharacterAugmentationAsset.csv:227`) has no newline and merges two records, so
  scan for `(name),(digits),(digits)` triples in place of splitting the line.
- `fellowship/Content/RawDataTables/**/*.csv` and the GameFeature plugin copies: 13,156 tuning constants. A `---,1,2,3,4`
  header declares tier columns, and a multi-value row has a value for each tier. Trailing `;` or whitespace text is a
  designer comment.

**2. Binary, no mappings needed.**

- `fellowship/AssetRegistry.bin`: every cooked asset with its class and cooked tags. A data asset's `PrimaryAssetName` is a
  **gameplay tag**, so it is the join key.
- `fellowship/Content/Localization/Game/<culture>/Game.locres`: 14,273 English strings under `ST_Items`, `ST_Abilities`,
  `ST_Gems`, `DT_HeroItems` and an unnamed GUID-keyed namespace.
- `global.utoc` script-object table: the names of all 49,682 native types. It is the denominator for coverage before
  anything parses.

**3. Cooked assets.** These need a `.usmap` ([usmap.md](usmap.md)). The usmap has the enum tables, so an enum property reads
as its member name. `EnumOrdinals.Members(mappings, name)` gives an enum's members by ordinal, and `AbilityCategories`
reads the `AbilityCategory` members through it.

**4. Textures.** See [export-contract.md](export-contract.md).

**5. Blueprint graphs.** `provider.ReadScriptData = true` gives each function body as an expression tree. See
[description-tokens.md](description-tokens.md).

## The join

A tag joins to its asset by name. 5,765 of 13,088 tags resolve:

| Route | Count | Applies to |
| --- | --- | --- |
| tag == `PrimaryAssetName` | 1,022 | data assets: mounts, visual collections, MTX, vendor items |
| tag == `AssetName` | 4,743 | ability and effect blueprints |
| unmatched | 7,323 | DataTable rows and generic slot ids |

Ten table-to-class pairings result, all coherent. Skip an asset name claimed by more than one asset. The 5,200 unmatched
`ItemID` tags are hero gear, gems and currencies living as **DataTable rows**.

`netId` is **per table**. Id 976 is `GA_Warmaster_MeleeInterrupt`, `GE_DD_Arbalist_RapidFire_Damage` and
`ItemID.HeroItem.Helena_SetB_Chest`. Always qualify it with the table.

## Heroes

Assets name a hero by codename (`CharacterID.Hero.Mosse`). The name in the game is `HeroName` on the 12
`BP_HeroMetaDataAsset_C` assets, and the join back to the codename is `HeroColor.NamedOverrideColor.RowName`, which reads
`game.game.hero-<codename>`. It is a data field, so it holds for Gunde, whose content is in its own plugin root. Take the
codename's spelling from the `CharacterID` tag table, as the colour row is lower case. **Derive this table, never hardcode
it.** Examples:

| Codename | In the game |
| --- | --- |
| Bowguy | Elarion |
| Firemage | Ardeos |
| Mosse | Sylvie |
| Sune | Xavian |
| Warmaster | Helena |

Others (Brimborn, Grim, Gunde, Ink, Mara, Meiko, Quetzal, Racket, Rime, Vigor, Lisa) resolve the same way. `Mara.Cat` and
the `.Tutorial` tags are variants of a hero: skip any tag with a further dot.

## Items

**One item id can be several differently named things.** Shared gear has a `DisplayNameByHero` map keyed by a hero tag, so
`ItemID 5224`, in builds up to 25647984, is Master Astronomer's Bracers, Feathered Wraps of the Raven God, Bracers of Everlasting Spirit, Bands of
the First Dryad and Sandworn Bands of the Fortress. The item's own `DisplayName` is an internal placeholder
(`Legendary_Wrists_A_CriticalStrike`). Of the maps keyed by a hero tag, the display name alone reaches a tooltip:
`Hero To Data Map` and `Hero To Ability Map` are internal. The icon is declared once as `DefaultIcon`, and the export
composes a variant of it for each rarity (`iconByRarity`).

**Every variant belongs in the one export.** The export has one line for each variant under the same item id, told apart by
`hero`, `heroes`, `armorType` and `primaryStat` (`DocumentVariants`). Read every line with the id: `ItemID 5798`, Roiling Cloak, has one for each hero. The extractor takes no
per-hero argument.

**An item's tooltip text is on four assets.** The item itself has the display name alone:

| Wanted | Where |
| --- | --- |
| display name | `DisplayNameByHero[hero]` on the item |
| granted ability | `GrantedAbilityMappingKey` + hero → a `CRDynamicItemGrantedAbilityMapping` row → a `CRCharacterAugmentationAsset` → its `GrantedAbilities` → that ability's `CRAbilityDataRow` |
| legendary stats | `LegendaryStats[]` → a `CRCharacterAugmentationAsset` each, with their own text |
| icon | `DefaultIcon` |

The granted-ability lookup is on the **pair** (mapping key, hero): 12 tables have 216 rows, each naming both. The tables
decide whether the ability belongs to the item or to a hero. A key with the same asset for all 12 heroes is one ability on
the item, and a key with a different one per hero is an ability per variant. An item with `AllowedHeroes` is those heroes
alone, however many the tables answer for.

**A relic-shaped item has no hero dimension.** `ItemID 5252` is `Ancient Poultry Fetish`, one name and one ability for
every hero:

| Wanted | Where |
| --- | --- |
| display name | `DisplayNameByArmorType`, one entry. The item's own `DisplayName` is its asset name. |
| item type line | `RuleSet` gameplay tag (`DynamicHeroItemRuleSet.Relic`). `HeroItemType` is an enum, read by ordinal (`10` here). |
| stat lines | `FixedSlots` names, joined to the `CRDynamicHeroItemSlotDefinition` table for the `ECRItemStat` of each |

Take a display name from any `DisplayName*` map, whatever its key, when the map has one distinct value. Several values mean
a dimension must be chosen first.

**An item's printed stats are computed by the client from rarity and item level.** `DA_StatCalculationSettings`
(`CRDynamicItemStatSettings`) has the coefficients: `PrimaryPowerBase` 1.03,
`FixedSlotCalculationSettings.PrimaryMultiplier` 0.525, `SecondaryMultiplier` 1.125. The formula is decoded in
[binary/items-and-stats.md](binary/items-and-stats.md) and implemented in `src/Fellowship.SDK/Calculations/`.

## Augmentations

**`CRCharacterAugmentationAsset` has three shapes, one of them with text.** A legendary stat has `DisplayName` and
`Description`. A granted ability usually has neither and names a gameplay ability in `GrantedAbilities`, whose
`CRAbilityDataRow` has the text. A talent has `GrantedGameplayTags` alone, and no text of its own
(`CAA_Talent_Firemage_AgonizingBlaze`). Follow `GrantedAbilities` wherever an augmentation is reached, including one
queried in its own right. Stopping at the augmentation gives an empty result for the tooltips with the most to show.

**Follow every entry in `GrantedAbilities`.** A talent grants several abilities, each with its own tuning. Stopping at the
first with a name dropped 421 tuning rows. Take the text from the first that has any, and union the numbers from all. The
same applies to a wrapper and the ability it wraps in one tuning namespace: merge both sides, as each reaches rows the other
does not.

## Abilities

**Abilities bind to constants through `FScalableFloat`.** A CDO property resolves to a curve-table row name:

```json
"CastingData": { "CastingDuration": {
  "Curve": { "CurveTable": "/Game/Abilities/DataTables/CT_AbilityConstants",
             "RowName": "Firemage.CastedPlacedAoe.CastTime" } } }
```

That row name is a key into the constants (`ConstantsTable`), and it resolves any ability's tuning.

**Row names are a namespace.** Every row of one ability is under that ability's name, so `Firemage.CastedPlacedAoe.*` is
Apocalypse's whole tuning set. Derive the candidate from the asset name (drop the `GA_`/`GE_`/`CA_` prefix, `_` becomes
`.`) and **accept it only when the tables have rows under it**.

**Designers spell one field several ways.** Range is `MaxRange` (154), `Max Range` (401), `MaxRangeRef` (117) and
`Max Range Ref` (25). Cast time is `CastingData.CastingDuration` (216) and `Casting Data.CastingDuration` (207). Normalise
before matching: spaces removed, trailing `Ref` dropped, case folded.

### Presentation

**Name, description and icon are on `CRAbilityDataRow`.** `CRGameplayAbility` extends `GameplayAbility` with 47 properties
(`CooldownDuration`, `AbilityCategory`, `TargetAcquisitionPolicy`) and none of the three. The rows are in **269
`CRAbilityDataRow` DataTables**, `DT_AbilityData_<Hero>` per hero and `DT_<Dungeon>_<Enemy>` per NPC: 1,330 rows keyed by
the ability's asset name.

| Field | Value |
| --- | --- |
| `Name` | display name, e.g. `Apocalypse` |
| `DynamicDescription` | `Text` with `{Token}` placeholders, and the `Tokens` array that resolves them |
| `DetailedDescription`, `2` | static description lines, with their numbers in the text |
| `DetailedDescription3` | **the resource the ability costs**: Mana, Spirit, Focus, Fury, Combo Points, Burning Ember. Read as a description it puts a bare "Mana" in 73 entities. The build has three real detail lines. |
| `UIIconTexture` | `FSlateBrush`. `ResourceObject` is the icon `Texture2D`, 256x256 `PF_DXT1` for hero abilities |
| `GameplayAbilityAsset` | soft class path back to the ability |

A row key sometimes has the generated-class `_C` suffix that a gameplay tag leaves off, and case varies
(`GA_Firemage_FireFrogs` tag, `GA_Firemage_Firefrogs` row), so match case-insensitively with the suffix stripped. **1,339 of
2,307** `GameplayAbility` names have a row. The rest are passives, targeting helpers and talent monitors with no tooltip.

Other types have their own row tables: `HeroItemTable` reads `CRHeroItemDataRow`, `ItemTraits` reads
`CRItemTraitsDefinitionRow`, `ModifierInfo` reads `CRModifierInfoDataRow` and `DungeonNames` reads `CRLevelInfoRow`. Match a
table by its row structure: a wrong row puts a wrong name in every record with no error.

### Effects

**An ability's scaling is on the effect it applies.** The presentation row's `{Token}` names one for 132 of 2,307
abilities. The ability's own properties cover the game: its damage effect is in an ordinary blueprint variable, named
`DamageEffect` (445), `DamageEffectRef` (90), `Damage Effect` (84), `DotEffect`, `BuffEffect` and a dozen more.
**Recognise an effect reference by its target**, through the `GameplayEffect` gameplay tag table. That table is the game's
own enumeration: it covers 2,513 of 2,515 `GE_`-named assets, and the two misses are `CRAoeActorBase` actors. Field name,
asset name and native parent class all mislead: the parent is `CRCostEffect`, `CRProcEffect`, `CRAbsorptionEffect`,
`CRLockoutGameplayEffect`, `CRInterruptGameplayEffect` or `CRChargeEffect` for 308 effects. Skip `/Script/...` values: a
native class shares its name with the tag and has no package.

### Cost

**An ability's cost is on its cost effect.** `CostGameplayEffectClass` points at a `CRCostEffect` blueprint whose
`Modifiers` have the spend on `Resources`, as a scalable float or a custom calculation. This reads only with a usmap that has
the propertyless leaf classes (`ClassScanner.ScanPropertylessClasses`). A usmap without them reads the CDO as empty.
`AbilityCosts` reads the modifier first.

A custom calculation can read the hero's pool: `GMMC_Lisa_ResourceManager` returns
`Round(MaxResources × ResourceCostInPercentage)` for an effect whose asset tags contain
`CustomAssetTags.Lisa.ResourceCost`, so Chrona costs are 30, 30 and 50. That walk already includes the pool, so
`WithSpentResource` does not multiply it again.

Where no modifier states a number, the cost is `<namespace>.Cost` / `.ManaCost` / `.ResourceCost` / `.SpiritCost`. The rows
sitting **directly** under an entity's namespace are 1,322 across the build, 102 of them costs. Deeper rows, `Talent.*` and
`Tier1.Level1.*`, belong to other entities. This is an inference from a naming convention, so log the count and label it. The
resource the cost is paid in is `DetailedDescription3`.

### Charges

**An ability's charge count is what its `GetMaximumCharges` Blueprint function returns for a character with no talents.**
Neither the row name nor the gate predicts it: in play, Fire Ball has 2 charges and its
`Talent.PlacedProjectileAoeHasCharges.NumCharges` row has a declared gate, while Apocalypse has 1 cast despite
`Talent.AddedCharges.MaxCharges` = 2 with no gate.

`MaximumCharges.Of` (`Extraction/MaximumCharges.cs`) walks the compiled function with `BareStateWalk`, in which every
`HasMatchingGameplayTag` test reads as false. `EntityResolver.Charged` reports a count of 1 as no charges, and an ability
without a compiled `GetMaximumCharges` has none. A function switching on an enum gives `chargesByLevelType`, keyed by member
name: Chickenize! has 2 in `Adventure` and 4 in every other level type. A body the walk cannot read throws, and names the
ability and the function. Build 25647984 has 25 abilities with `charges`, Fire Ball among them.

## Talents and gates

**A `Talent` segment in a row name is naming, NOT gating.** 1,457 rows across 647 entities have one, and **37 entities
declare an actual gate**. A talent folded back into its ability leaves its name in the row, so such a row is usually
unconditional. Group by the name to find it: `Talent.<Name>.<field>`, `Talents.<Name>.<field>` and
`<Hero>.Talent.<Name>.<field>` all key on the marker. **Do not label the group conditional.**

The real gate is a tag property the asset declares beside the value: `TalentPlacedProjectileAoeHasChargesTag` next to
`TalentPlacedProjectileAoeHasChargesNumChargesRef`, joined to the group by the tag's last segment. **10 of the 61 declared
gate tags are granted by nothing in the build**. Each is a removed talent. Keep "declared" and "granted" separate:
`Entity.TalentGates` is the asset's requirement, and `Entity.GrantedTags` (an augmentation's `GrantedGameplayTags`) is what
opens it. A talent's entire content is that tag list. Dropping it left 362 augmentations as bare names. Both are extractor
fields: the exported `grantedTags` is an effect's tags.

Fire Ball declares a gate for its 2 charges and `CAA_Talent_Firemage_ReignOfFire` grants it. Apocalypse's
`Talent.AddedCharges.MaxCharges` = 2 has **no** gate, no talent grants such a tag, and no `AddedCharges` asset exists: the
name is a leftover. Infer nothing from the row name in either direction.

**A declared gate can differ from runtime behaviour, and the goal is runtime behaviour.** Fire Ball has two charges in play
without Reign of Fire. **Report the value as the entity's and keep the declaration beside it as provenance.** The installed
pak has `Seasonal.Season03` tags, so a screenshot can be from another season.

**A talent's numbers are under the ability it modifies.** `CAA_Talent_Rime_GlacialAssault` matches no tuning prefix. Its
rows are `Rime.CastedProjectileDamageOrbSpender.Talent.InstantAndBonusDamage.*`. Derive that from the granted tag: strip
`Talents.`, insert a `Talent` segment before the last part, and validate against the table. 149 of 231 granted talent tags
resolve. Take **every** depth below a talent namespace. An ability takes depth 1 alone. Nothing nests inside a
talent. Without this, Glacial Assault has no `DamageMultiplier` = 1.4, the "40% more damage" in its own text, because no
property on any asset points at that row.

**A talent's text and its row can disagree in the game.** Glacial Assault says "20% of the initial damage", and the row is
`DamageToAoe.DamageScaler` = 0.3 with the designer comment `was 0.20`. The tuning moved and the string did not. Read the
comment column before blaming the extractor.
