# Worked examples

Each example is a description token with no value, or the wrong one, in the first export of build 27271866. The routes a
token takes to its value are in [description-tokens.md](description-tokens.md).

To run one against that export, put commit `78da75e6`'s `entities.jsonl` and `settings.json` of `export-27271866` in a
temporary folder named `export-27271866`, and name it:

```
dotnet run tools/trace.cs -- effect 1869 --export <folder>
```

Assets are named without their folders. Readers are in `src/FellowshipExtractor/Extraction/`. Extractor tests are in
`TokenMagnitudeTests`, and its `EveryDescriptionTokenPrints` fails for any description token with no value.

| `Type` in the declaration | Example |
| --- | --- |
| `AttributeCalculation` | 1 |
| `ModMagnitudeCalc` | 2, 3 |
| `CustomSourceFunction` | 4 |
| `PresetCalculation` | 5 |
| `AbilityDynamicTextFloat` reading a map | 6 |
| No declaration on the entity's asset | 7, 8 |
| A value, and the wrong one | 9 |
| The first candidate is wrong | 10 |
| The export has the value and the page does not | 11, 12 |

## 1. A modifier on the effect itself

- **Symptom:** Skystrider's Grace, `Increases haste by {value}.` The build before printed 40% as literal text.
- **Trace:** `effect 1869`
- **Answer:** `Type = ECRDynamicTextTokenType::AttributeCalculation`, `Attribute = Haste`, then
  `Modifiers[0].ModifierMagnitude.ScalableFloatMagnitude = Bowguy.ProcHasteBuff.HasteIncrease = 0.3`, "modifier of
  Haste, the attribute the token reads".
- **Property:** `GE_Bowguy_ProcHasteBuff_Buff`, `Modifiers[0]`.
- **Reader:** `TokenMagnitudes.Modified`
- **Test:** `AnEffectTokenHasTheMagnitudeOfItsSource(1869, "value", 0.3)`

The previous build's number is a hint alone: the value itself fell from 0.4 to 0.3.

## 2. A magnitude class that reads a set-by-caller value

- **Symptom:** Spirited Vortex, `{dogeChance} Dodge Chance`.
- **Trace:** `effect 1570 --token dogeChance`
- **Answer:** `ModMagnitudeCalc = GMMC_Meiko_DurationalAoeDamageBuff_GetDodgeChance`. Its `CalculateBaseMagnitude`
  returns the spec's modified `DodgeChance`. That modifier is `set by caller SetByCaller.DodgeChance`, and
  `GA_Meiko_DurationalAoeDamageBuff` assigns the tag.
- **Property:** `GA_Meiko_DurationalAoeDamageBuff`,
  `Dodge Chance = Meiko.DurationalAoeDamageBuff.DodgeChanceIncrease = 0.15`.
- **Reader:** `TokenMagnitudes.Calculated`, then `SetByCallerScalings.Supplied`
- **Test:** `AnEffectTokenFollowsTheRowOfItsSource(1570, "dogeChance", ...)`

The declaration's `Attribute` is `IncomingDamageMultiplier`, and the class reads `DodgeChance`. The class decides.

## 3. A magnitude class with a value at each rank

- **Symptom:** The Trickster, `You have {value} increased Critical Strike chance.`
- **Trace:** `effect 3181`
- **Answer:** `CalculateBaseMagnitude` returns `GetScalableFloatValueAtLevel(self.AdditionalCritChance, ...)`, and
  `AdditionalCritChance = Finesse.PowerToIncreasedCritChance.AdditionalCritChance = 0.025 / 0.04 / 0.064 / 0.1`.
- **Property:** `GMMC_Finesse_PowerToIncreasedCritChance`, `AdditionalCritChance`.
- **Reader:** `TokenMagnitudes.Calculated`, which fills `ranks`
- **Test:** `ARankedTokenHasEveryRank`

## 4. A text function on the ability

- **Symptom:** Forbidden Technique, `Your Damage Reduction is increased by {Increase}.`
- **Trace:** `effect 3140`
- **Answer:** `CustomSourceFunction = GetDamageReductionText`. The function formats the effect's magnitude as
  `{values}%`. The effect's modifier is `set by caller SetByCaller.DamageReduction`, and the ability assigns it
  `Damage Reduction Per Stack` times `Previous Stack Amount`.
- **Property:** `GA_Meiko_Passive_Talent_MeleeDamageImmediateSelfBuff_DamageBuilder_Active`,
  `Damage Reduction Per Stack = Meiko.MeleeDamageImmediateSelfBuff.Talent.DamageBuilder.DamageReductionPerStack = 0.012`.
- **Reader:** `TokenMagnitudes.Sourced`. The export's 0.012 is the value at one stack.
- **Test:** `EveryDescriptionTokenPrints`, which checks that a value is present and leaves the number unchecked

The token declares `ShowPercent` and the function multiplies by 100, so the reader divides by 100.

## 5. A duration on another effect

- **Symptom:** Greater Warpstones, `prevents a player from using a Warpstone for {duration}.`
- **Trace:** `dungeon-affix 35 --token duration`
- **Answer:** `Type = ECRDynamicTextTokenType::PresetCalculation`, `Calculation = ...::Duration`,
  `Object = GE_DungeonModifiers_Warpstones_Cooldown`, then
  `DurationMagnitude.ScalableFloatMagnitude = Warpstones.Cooldown = 90`, "the token's Calculation is Duration".
- **Property:** `GE_DungeonModifiers_Warpstones_Cooldown`, `DurationMagnitude`.
- **Reader:** `EntityResolver`, the modifier branch that gives a single `Constants` entry as `value`
- **Test:** `ADungeonAffixTokenHasAValue(35, "duration", 90, null)`

With no `Object`, the duration is the entity's own: effect 2873's `{Duration}` is 4, through
`EntityResolver.OwnTiming`.

## 6. A map keyed by hero or league

- **Symptom:** The Wolf's Guile, `Your Damage Reduction is increased by {increase}.`
- **Trace:** `effect 2857`
- **Answer:** `ResolveDynamicTextFloat, identifier 0` returns 1 minus `DamageReduction` of `GetStruct`, and `GetStruct`
  is `Map_Find(self.Hero To Data Map, CRFellowshipCharacter::GetHeroIDFromClass(...))`.
- **Property:** `GA_Perk_Passive_InstantHealDamageReductionBuff`,
  `Hero To Data Map[<hero>].DamageReduction = Perk.InstantHealDamageReduction.Medium.IncomingDamageScaler = 0.88` and
  its siblings. The value differs by hero, so the document has `valueByHero`.
- **Reader:** `TokenMagnitudes.ByHero`
- **Test:** `ATokenAHeroMapAnswersHasAValueForEachHero`

Ability 2333's `{percentage}` is the same route with a map keyed by league: `Health Factors[League.ID.Casual1]` to
`Casual3` are 0.5, 0.4 and 0.25. `MappedTextFloats` reads it, and `EveryDescriptionTokenPrints` alone checks it.

## 7. Arguments on the table row

- **Symptom:** Lunarlight Mark, `Show your mastery of {heroName} by using one of his signature abilities`.
- **Trace:** `item 5454`
- **Answer:** `declared in no text read`, then further up, under `rest of DT_PlayerProfile_Avatar_Items [...]`:
  `AcquireCondition.Args[1].Key = heroName` and `AcquireCondition.Args[1].HeroId = CharacterID.Hero.Bowguy`.
- **Property:** the row's `AcquireCondition.Args`, keyed by token name. The argument's `Source` names the field with the
  value: `HeroId`, or `IntValue` for item 6220's `{year}`, 2026.
- **Reader:** `CustomizationItems.Filled`
- **Test:** `ACustomizationItemsDescriptionHasItsArguments` for `{heroName}`; `EveryDescriptionTokenPrints` for the rest

## 8. The text of another entity

- **Symptom:** Iron Spikes, `{Armor}`, `{Duration}` and `{PPM}`, with `NO VALUE and no placeholder`.
- **Trace:** `effect 2108`
- **Answer:** under Presentation, the effect `declares: armorIncrease, damage` and is `undeclared: Armor, Duration, PPM`,
  while `DT_ItemTraits [IncomingDamageToDefenceAndDamage]` has the same text and `declares: Armor, Damage, Duration, PPM`.
- **Property:** `DT_ItemTraits`, row `IncomingDamageToDefenceAndDamage`, `DynamicDescription.Tokens`. `{PPM}` is
  `Trait.IncomingDamageToDefenceAndDamage.PPM = 1.5`.
- **Reader:** `AugmentationRows.ForDynamicText`, which takes the trait's text and placeholders
- **Test:** `AnEffectWithItsTraitsTextHasTheTraitsDescription`

## 9. The trace reports no fault

- **Symptom:** Howling Tempest, `Slowed by {slow}`, had coefficient 3.176. A token with a value passes
  `check-not-in-the-build.cs`.
- **Trace:** `effect 3329`
- **Output:** `export: coefficient 3.176`, then `same number: GE_NF_DruidElementalist_PlacedAoe_Damage  Executions[0]...`.
  It lists no candidates, because the token has a value.
- **Then:** read the declaration. `Type = AttributeCalculation` with `Attribute = MoveSpeed` is a modifier, and the
  matching number is a damage coefficient in the linked effect. Print the asset:

  ```
  dotnet run tools/trace.cs -- asset GE_NF_DruidElementalist_PlacedAoe_SlowDamage
  ```

  `Modifiers[0].Attribute = MoveSpeed` and
  `Modifiers[0].ModifierMagnitude.ScalableFloatMagnitude = NF_DruidElementalist.PlacedAoe.Slow.MoveSpeedMultiplier = 0.7`.
  With `InvertValue`, it prints 30%.
- **Reader:** `TokenMagnitudes.Modified`, which now runs before the linked effect's coefficient
- **Test:** `AnEffectTokenHasTheMagnitudeOfItsSource(3329, "slow", 0.7)`

## 10. The first candidate is wrong

- **Symptom:** Nullification, `Active conduits deal {ConduitDamageScale} damage per stack.`
- **Trace:** `effect 2904 --token ConduitDamageScale`
- **Output:** `ConduitDamageScalePerStack, a row no constants CSV and no curve table has`. Two candidates tie at 8. The
  first is `DamageScalePerStack = 1.2`, the modifier of another token. The second is
  `EmpoweredConduitDamageScalePerStack = 1.25`.
- **Then:** a tie is decided by the asset. Print the parent the candidates name:

  ```
  dotnet run tools/trace.cs -- asset GE_ST_BossGatekeeper_TankCone_DestroyConduitBossBuff
  ```

  `Modifiers[1].SourceTags.RequireTags = CustomAssetTags.ST.BossGatekeeper.Conduit.Damage` is on the 1.25 modifier, so
  1.25 is the conduits' and 1.2 is everything else's.
- **Reader:** `TokenMagnitudes.Renamed`, which takes the one modifier in the same scope whose row name ends in the
  missing row's last segment
- **Test:** `AnEffectTokenHasTheMagnitudeOfItsSource(2904, "ConduitDamageScale", 1.25)`

`trace.cs -- refs ST_BossGatekeeper.TankCone.DestroyConduitBuff.ConduitDamageScalePerStack` lists the token alone, so the
game's own text reads a row that is absent. 1.25 is the modifier's real value, and the number the game prints there is
unknown.

Where neither the asset nor a function it calls has the number, the `not read` line of the trace lists the remaining places.
Go down the ladder in [reading-assets.md](reading-assets.md) from there.

## 11. Codex: a page rendered text with no values

- **Symptom:** 72 lines of `/patch-notes` read `not in the build`, effect 1869's among them, and some of those entities
  had their values.
- **Trace:** `effect 1570 --token period` prints `export: value 2`, so the export is right and the page is wrong.
- **Cause:** `PatchNotes.razor` called `Text.Plain(field.Newer)` with no substitutions.
- **Fix:** `PatchNotesService` resolves each text against its own build's document.
- **Test:** `PatchNotesFileTests.A_note_reads_each_text_with_its_own_builds_values`

## 12. Codex: a component read the wrong field

- **Symptom:** the tooltip of The Dragon's Embrace prints one token, `{uniqueHeroDescription}`.
- **Trace:** `ability 2074` prints `the export's descriptionsByHero.Aeona` against each `DT_DynamicText_Hero_*` row, so
  the export has a whole sentence for each hero.
- **Cause:** `TipProse.razor` read `Description` alone.
- **Fix:** it reads `DescriptionsByHero` first, for the hero in view.
- **Test:** `check-not-in-the-build.cs` alone. `VerifiedTokenTests.AHeroSentenceReadsItsAbsorbThroughTheHeroToDataMap`
  checks the sentences in the export.
