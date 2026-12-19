# Description tokens and tooltip numbers

## Anatomy of a tooltip

Cast time and cooldown come from constants (`<Hero>.<Ability>.CastTime`, `.Cooldown`). A `{Token}` names the gameplay
effect that produces the number. That effect's
`Executions[].CalculationModifiers[].ModifierMagnitude.ScalableFloatMagnitude` names the curve row, and its
`AttributeToCapture` names the stat.

Apocalypse (`GA_Firemage_CastedPlacedAoe`, GameplayAbility 1273) resolves to
`Firemage.CastedPlacedAoe.Damage.IntellectCoefficient = 24.07` capturing `Intellect`, with cast 3.0s and cooldown 45s.
Damage prints as `coefficient x primary stat` over a band. A screenshot with `18,835 - 23,021` is midpoint 20,928 x 0.9 and
x 1.1, and the constant's comment `was 22.03 then 20.9285` dates it to an earlier balance pass. The stat value is a runtime
input: the character's own.

## A token's value

**A `{Token}` must have enough to compute its number: the attribute and the coefficient.** A pointer to an effect alone
reconstructs nothing.

`dotnet run tools/trace.cs -- <type> <id>` prints where an entity's tokens get their values. The routes are:

**1. By identifier, the exact route.** A token has an `AbilityDynamicTextFloatIdentifier`. The ability's
`ResolveDynamicTextFloat` or `ResolveDynamicTextFloatRange` switches on it, and each case reaches a different property
through `GetScalableFloatValue`. Sweeping Strike's identifiers 0 and 1 give `BloodRushDuration` 6 and `BloodRushHeal`
0.05, and Heavy Strike's 0, 1 and 2 give 5.66, 1.698 and 1.98 of Strength. Where the identifier exists, use it. Pairing a
token to a property by name is a guess. `DynamicTextFloats.cs` reads this route.

**2. By the effect its `Object` names.** 44 of the 229 tokens with an `Object` name the ability that owns the token, and
native code works those out from the ability's own tuning. Resolving one as an effect loads the ability's own CDO and
claims every constant on it: Fire Ball (`GA_Firemage_PlacedProjectileAoe`, 1260) had all 14 of its constants moved into
`{FireBallDirect}`, leaving 6 on the ability. Compare the token's object with the owning asset name, both with `_C`
stripped, and leave a self-naming token bare. The `Type` ordinal does not decide it: type 2 is self on 19 of 23 tokens.

**3. By the tuning row that names itself**: `AoeDamageIntellectCoefficient`, `DamageStrengthCoefficient`,
`AgilityCoefficient`. The row's **last segment must end** in `<Attribute>Coefficient`. That separates Fire Ball's
`AoeDamageIntellectCoefficient` (the direct hit) from its `DotIntellectCoefficientPerTick`. 278 of 404 placeholders
resolved this way. Two rows that both qualify are ambiguous, as in Temporal Barrage's heal and damage rows, and need route
1. Fire Ball at 100 Intellect: `5.8482 x 100` = 585, shown 526-643.

**An effect's own numbers.** Its `AttributeName` fields give the captured attributes and `CurveBindings` the coefficient.
`GA_Gunde_AoeDamageAndStun` resolves to `Gunde.AoeDamageAndStun.DamageStrengthCoefficient = 0.56` capturing `Strength`,
and its own text reads "56% Strength". That agreement is the verification.

## Blueprint functions

`provider.ReadScriptData = true` fills `UStruct.ScriptBytecode` with parsed `KismetExpression` trees. `UStruct` is in
`CUE4Parse.UE4.Objects.UObject`, and `KismetExpression` is in `CUE4Parse.UE4.Kismet`. `StatCalculation.cs`
reads the stat pool coefficients out of `EX_CallMath` chains.

The build's 7,715 `BlueprintGeneratedClass` packages declare 13,044 distinct function names, 595 of them in more than one
class. That count separates a base-class hook from a one-off graph function. Check these hooks first:

| Hook | Classes | Answers |
| --- | --- | --- |
| `K2_ActivateAbilityFromEvent` | 1,260 | the ability's own activation graph |
| `CalculateBaseMagnitude(Spec)` | 84 | a gameplay effect's magnitude, where a curve row does not |
| `GetDynamicTooltipData(CharacterToPerformAbility)` | 44 | a tooltip payload assembled per character |
| `ResolveDynamicTextFloat(Source, Token)` | 43 | one `{Token}` as a single number |
| `GetMaximumCharges(AbilitySystemComponent)` | 36 | charges, computed |
| `ResolveDynamicTextFloatRange(Source, Token, out Min, out Max)` | 17 | one `{Token}` as a banded number |
| `ModifyAbilityCostForUI(ASC, AbilityCostType, BaseCost)` | 4 | a cost the UI prints after adjustment |

The range form states the whole damage formula. Fire Ball's reads
`coefficient x Intellect x (Expertise + 1) x talentScaler`, then `x 1.1` and `x 0.9`. Its 5.8482 of Intellect matches the
applied effect's `CurveBindings`, so two routes agree.

`SelectFloat(a, b, condition)` is a talent or proc branch. Take `b`, the branch with the conditional thing inactive:
the state a bare tooltip shows. Face Breaker's `b` multiplies by `Proc.NotActive.DamageMultiplier` 0.2, so it gave 1.183
where the raw `StrengthCoefficient` row was 5.915.

**`Expertise` is a damage multiplier as well as a rating.** Every range function that scales damage reads
`CRHeroAttributeSet:Expertise` and multiplies by `(Expertise + 1)`. Each ability declares it, so it is a flag on the
placeholder (`scalesWithExpertise`), applied only when a value is supplied, as haste divides a tickrate.

## The damage band

The band's width comes from these, in order (`Spread.cs`, `GameplayEffects.SpreadOverride`):

1. An effect whose `CalculationModifiers` override the transient aggregator `SetByCallerTags.Spread` states its own spread,
   as a literal or a curve row. `AbilityCoefficientTests.AStatedSpreadWinsOverTheBandThePresetDefaultsTo` pins one at 0.4.
2. Otherwise the effect's `EffectCalculationPreset` row in `DT_EffectCalculationPresets` gives `DefaultSpread`. Build
   27271866 has 28 rows: 20 at 0.2 and 8 at 0.

A spread is the whole width: 0.2 prints x 0.9 and x 1.1. The bytecode of every `ResolveDynamicTextFloatRange` first read
has the literals 0.9 and 1.1, so read the band there where the function exists.

**A `.Spread` tuning row with no such override reaches no card.** The 475 rows read 0.2, 0.4, 0.1, 0, 0.5 and 1. Skull
Crusher settles it, as one card with two numbers from one namespace: `Ink.HeavySingleTargetAttack.Spread` is 0.1 and
`Ink.HeavySingleTargetAttack.Lightning.Spread` is 0.2, and at 100 Strength the game prints `1,044 - 1,276` (11.6 x 100) and
`365 - 446` (4.06 x 100), both ±10%. Reading the rows as widths renders 32 abilities at half their band, Skull Crusher
and Greater Heal among them.
