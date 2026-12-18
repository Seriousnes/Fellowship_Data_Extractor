using System.Text.Json.Nodes;

namespace FellowshipExtractor.Tests;

/// <summary>A record's values are its own asset's, and none of a neighbour's.</summary>
public sealed class AttributionTests
{
    private static JsonObject Document(EntityType type, int id) =>
        Export.Loaded.Documents.Single(document => document.Type == type && document.Id == id).Body;

    private static double? Number(JsonObject document, string field) => document[field]?.GetValue<double>();

    private static int[] Ids(JsonNode? references) =>
        [.. references?.AsArray().Select(reference => reference!["id"]!.GetValue<int>()) ?? []];

    private static string[] Strings(JsonNode? list) =>
        [.. list?.AsArray().Select(text => text!.GetValue<string>()) ?? []];

    private static string[] Tuning(EntityType type, int id) =>
        [.. Document(type, id)["tuning"]?.AsObject().Select(entry => entry.Key) ?? []];

    /// <summary>Carrion Onslaught's proc states the duration, and the effect dropping its feathers the period.</summary>
    [Theory]
    [InlineData(3256, 12d, null)]
    [InlineData(3257, null, 2d)]
    [InlineData(1508, 30d, null)]
    [InlineData(3140, 18d, null)]
    [InlineData(1015, 16d, 1.5)]
    public void AnEffectHasTheDurationAndPeriodItStates(int id, double? duration, double? period)
    {
        var effect = Document(EntityType.Effect, id);

        Assert.Equal(duration, Number(effect, "duration"));
        Assert.Equal(period, Number(effect, "period"));
        Assert.Equal(duration is null || period is null, effect["ticks"] is null);
        Assert.Equal(duration is null, effect["fieldSources"]?["duration"] is null);
        Assert.Equal(period is null, effect["fieldSources"]?["period"] is null);
    }

    [Fact]
    public void AnInfiniteEffectHasNoDuration() =>
        Assert.DoesNotContain(
            Export.Loaded.Documents,
            document => document.Type == EntityType.Effect &&
                        document.Body["durationPolicy"]?.GetValue<string>() == "Infinite" &&
                        document.Body["duration"] is not null);

    /// <summary>The namespace of 2393's one row is Owed in Blood's, and another ability binds the other rows of it.</summary>
    [Fact]
    public void AnAbilityInAnothersNamespaceHasNoRowAnotherBinds()
    {
        Assert.Contains("MaxStacks", Tuning(EntityType.Ability, 2393));
        Assert.DoesNotContain("PercentageOfStacksToRemoveOnDeath", Tuning(EntityType.Ability, 2393));
        Assert.Null(Document(EntityType.Ability, 2393)["range"]);
        Assert.Contains("PercentageOfStacksToRemoveOnDeath", Tuning(EntityType.Ability, 2298));
    }

    [Theory]
    [InlineData(EntityType.Ability, 2244)]
    [InlineData(EntityType.Talent, 677)]
    public void ARowOfAnUnreadVariableIsLeftOut(EntityType type, int id)
    {
        Assert.Contains("AdditionalOrbResources", Tuning(type, id));
        Assert.DoesNotContain(Tuning(type, id), key => key.EndsWith("AdditionalSpiritPoints", StringComparison.Ordinal));
        Assert.DoesNotContain(
            Document(type, id)["constants"]?.AsObject().Select(entry => entry.Key) ?? [],
            key => key.EndsWith("AdditionalSpiritPoints", StringComparison.Ordinal));
    }

    /// <summary>1089 has the healing effect 1507 in a variable its graph leaves unread. 1508 grants 1089 to 1090.</summary>
    [Theory]
    [InlineData(1089, new[] { 1509, 3140 })]
    [InlineData(1090, new[] { 1508, 1509, 3140 })]
    public void AnEffectOfAnUnreadVariableIsNotApplied(int ability, int[] effects)
    {
        Assert.Equal(effects, Ids(Document(EntityType.Ability, ability)["applies"]).Order());
        Assert.Null(Document(EntityType.Effect, 1507)["appliedBy"]);
    }

    /// <summary>
    /// 1591 holds 2339 in a variable its graph never names, and no other asset names 2339. Shield Slam, 977, binds and
    /// reads the absorb row under 2339's namespace.
    /// </summary>
    [Fact]
    public void AnEffectOfAnUnreadVariableIsUnread()
    {
        const string Namespace = "Warmaster.Talent.MeleeCleaveAbsorbBuff.ReducedDamageReflectDamage";

        var effect = Document(EntityType.Effect, 2339);
        var talent = Document(EntityType.Talent, 390)["tuning"]!;
        var divider = talent[$"{Namespace}.IncomingDamageDivider"]!;
        var absorb = talent[$"{Namespace}.AbsorbDamageMultiplier"]!;

        Assert.True(effect["unread"]!.GetValue<bool>());
        Assert.Equal(2339, divider["owner"]!["id"]!.GetValue<int>());
        Assert.True(divider["unread"]!.GetValue<bool>());
        Assert.True(effect["tuning"]!["IncomingDamageDivider"]!["unread"]!.GetValue<bool>());
        Assert.Equal(("ability", 977), (absorb["owner"]!["type"]!.GetValue<string>(), absorb["owner"]!["id"]!.GetValue<int>()));
        Assert.Null(absorb["unread"]);
    }

    [Fact]
    public void NoRecordAppliesAnUnreadEffect()
    {
        var unread = Export.Loaded.Documents
            .Where(document => document.Type == EntityType.Effect && document.Body["unread"] is not null)
            .Select(document => document.Id)
            .ToHashSet();

        string[] applying = ["applies", "grants", "overflowEffects", "effectAppliedToTheInstigatorOfTheMainEffect", "effectAppliedToTheOwnerOfTheMainEffect"];

        Assert.NotEmpty(unread);
        Assert.DoesNotContain(
            Export.Loaded.Documents,
            document => applying.Any(field => document.Body[field] switch
            {
                JsonArray many => many.Any(reference => Applied(reference, unread)),
                JsonObject one => Applied(one, unread),
                _ => false,
            }) || (document.Body["commitTriggers"]?.AsArray() ?? []).Any(trigger =>
                (trigger!["applies"]?.AsArray() ?? []).Any(reference => Applied(reference, unread))));
        Assert.DoesNotContain(
            Export.Loaded.Documents,
            document => unread.Contains(document.Id) && document.Type == EntityType.Effect &&
                        (document.Body["appliedBy"] ?? document.Body["linkedBy"] ?? document.Body["appliedOnCommitOf"]) is not null);
    }

    private static bool Applied(JsonNode? reference, IReadOnlySet<int> effects) =>
        reference?["type"]?.GetValue<string>() == "effect" && effects.Contains(reference["id"]!.GetValue<int>());

    /// <summary>
    /// An effect has one applier. It has none where several abilities or effects apply it, and a record of another type
    /// applies an effect through an ability.
    /// </summary>
    [Fact]
    public void AnEffectIsAppliedByARecordApplyingIt()
    {
        var appliers = new Dictionary<int, HashSet<(EntityType Type, int Id)>>();

        foreach (var document in Export.Loaded.Documents)
        {
            foreach (var applied in document.Body["applies"]?.AsArray() ?? [])
            {
                var effect = applied!["id"]!.GetValue<int>();

                if (applied["type"]!.GetValue<string>() != "effect" ||
                    (document.Type, document.Id) == (EntityType.Effect, effect)) continue;

                if (!appliers.TryGetValue(effect, out var held)) appliers[effect] = held = [];

                held.Add((document.Type, document.Id));
            }
        }

        var wrong = new List<string>();

        foreach (var (effect, held) in appliers)
        {
            var own = held.Where(applier => applier.Type is EntityType.Ability or EntityType.Effect).ToArray();
            var expected = own.Length > 0 ? own : [.. held];
            var stated = Document(EntityType.Effect, effect)["appliedBy"];

            var applies = stated is null
                ? expected.Length > 1
                : expected.Any(applier =>
                    applier.Id == stated["id"]!.GetValue<int>() &&
                    applier.Type.ToString().Equals(
                        stated["type"]!.GetValue<string>().Replace("-", ""), StringComparison.OrdinalIgnoreCase));

            if (!applies) wrong.Add($"effect {effect} of {string.Join(", ", expected)}");
        }

        Assert.Empty(wrong);
    }

    [Theory]
    [InlineData(285, "effect", 286)]
    [InlineData(816, "effect", 818)]
    [InlineData(73, "weapon-power", 350)]
    public void AnEffectOfAnEffectOrAPowerIsAppliedByIt(int id, string type, int applier)
    {
        var stated = Document(EntityType.Effect, id)["appliedBy"]!;

        Assert.Equal((type, applier), (stated["type"]!.GetValue<string>(), stated["id"]!.GetValue<int>()));
    }

    /// <summary>
    /// 285, 591, 2381 and 2783 have a school tag and no ability applying them. 64's tag is Physical, and the ability
    /// applying it is Frost. 3236's tag is Physical, and the ability applying it is Bleed. 391 is a hit with no tag, and
    /// the ability applying it is Physical. 1510 has no tag and is no hit.
    /// </summary>
    [Theory]
    [InlineData(285, "Magic / Frost")]
    [InlineData(591, "Magic / Necromancy")]
    [InlineData(2381, "Magic / Nature")]
    [InlineData(2783, "Magic / Nature")]
    [InlineData(64, "Physical")]
    [InlineData(3236, "Physical / Bleed")]
    [InlineData(391, "Physical")]
    [InlineData(1510, null)]
    public void AnEffectHasTheSchoolOfItsOwnTag(int id, string? school) =>
        Assert.Equal(school is null ? [] : [school], Strings(Document(EntityType.Effect, id)["schools"]));

    [Fact]
    public void EveryEffectWithASchoolTagHasASchool() =>
        Assert.DoesNotContain(
            Export.Loaded.Documents,
            document => document.Type == EntityType.Effect &&
                        document.Body["schools"] is null &&
                        Strings(document.Body["effectTags"]).Any(FellowshipExtractor.Extraction.EffectAssetTags.IsSchool));

    /// <summary>
    /// 1493's Blueprint parent binds the cast. 724's graph casts the second of its two casting structs. 299's graph
    /// casts neither, and 371 is a passive with the namespace of the ability granting it.
    /// </summary>
    [Theory]
    [InlineData(1493, 4d)]
    [InlineData(724, 2d)]
    [InlineData(299, null)]
    [InlineData(371, null)]
    public void AnAbilityHasTheCastTimeItsGraphReads(int id, double? seconds) =>
        Assert.Equal(seconds, Number(Document(EntityType.Ability, id), "castTime"));

    [Fact]
    public void AnAbilityHasTheCoefficientOfItsBlueprintParent() =>
        Assert.Equal(9, Document(EntityType.Ability, 1493)["coefficients"]![0]!["value"]!.GetValue<double>());

    /// <summary>The effect dealing the damage has the coefficient its helper ability has none of.</summary>
    [Theory]
    [InlineData(1088, 1569, "AgilityCoefficient", 1.0556)]
    [InlineData(1114, 1557, "AgilityCoefficient", 7.46)]
    [InlineData(1972, 2688, "IntellectCoefficient", 14.54)]
    [InlineData(1914, 2567, "DamageStrengthCoefficient", 0.9)]
    public void ACoefficientIsOnTheEffectDealingIt(int helper, int effect, string name, double value)
    {
        Assert.Null(Document(EntityType.Ability, helper)["coefficients"]);
        Assert.Contains(
            Document(EntityType.Effect, effect)["tuning"]!.AsObject(),
            entry => entry.Value!["name"]!.GetValue<string>() == name && entry.Value["value"]!.GetValue<double>() == value);
    }

    /// <summary>2285 binds the row, and 2298 alone has its namespace by name.</summary>
    [Fact]
    public void AnAbilityHasTheRowItBindsInAnothersNamespace()
    {
        var row = Document(EntityType.Ability, 2285)["tuning"]!["Gunde.DotTransfer.PercentageOfStacksToRemoveOnDeath"]!;

        Assert.Equal(0.5, row["value"]!.GetValue<double>());
        Assert.Null(row["owner"]);
    }

    /// <summary>
    /// The duration is effect 3256's and the period 3257's, and 2306 binds neither. Razor Crash's namespace has its
    /// ability's name, and its description prints the 5 seconds.
    /// </summary>
    [Theory]
    [InlineData(2306, null)]
    [InlineData(1615, 5d)]
    public void AnAbilityHasTheDurationOfItsOwnNamespaceAlone(int id, double? duration)
    {
        var ability = Document(EntityType.Ability, id);

        Assert.Equal(duration, Number(ability, "duration"));
        Assert.Null(ability["period"]);
    }

    /// <summary>The effect granting the ability has the number its description prints.</summary>
    [Theory]
    [InlineData(1574, "3", "effect 2306")]
    [InlineData(2023, "4", "effect 1376")]
    public void ADescriptionNumberIsOnTheEffectGrantingTheAbility(int ability, string number, string effect)
    {
        var audited = TooltipAudit.Run(Export.Loaded.Documents)
            .First(found => found.Type == "ability" && found.Id == ability && found.Number == number);

        Assert.Equal(TooltipNumberStatus.Linked, audited.Status);
        Assert.Contains(effect, audited.Evidence, StringComparison.Ordinal);
    }

    /// <summary>The Wolf's Guile's token names PhysicalDamageReduction, and its ability's function answers the token.</summary>
    [Fact]
    public void ATokenAnAbilityAnswersHasNoAttributeOfItsOwn()
    {
        var effect = Document(EntityType.Effect, 2857);

        Assert.Equal(["IncomingDamageMultiplier"], Strings(effect["scalesOff"]));
        Assert.Null(effect["placeholders"]![0]!["scalesOff"]);
        Assert.Equal(0.15, effect["placeholders"]![0]!["valueByHero"]!["Meiko"]!.GetValue<double>());
    }
}
