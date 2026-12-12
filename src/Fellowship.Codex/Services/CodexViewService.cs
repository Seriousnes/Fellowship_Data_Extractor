using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Reflection;
using System.Text;
using System.Text.Json;

using Fellowship.SDK.Client;
using Fellowship.SDK.Documents;

using Microsoft.AspNetCore.Components;

using Fellowship.Codex.Models;

using static Fellowship.Codex.Models.CodexView;

namespace Fellowship.Codex.Services;

public sealed record TooltipLink(string? Address, string? Body);

public interface ICodexViewService
{
    IEntityStoreService Store { get; }

    ICodexService Codex { get; }

    IDesignTokenService Tokens { get; }

    IChromeAssetService Chrome { get; }

    [return: NotNullIfNotNull(nameof(icon))]
    string? Icon(string? icon);

    string? Icon(EntityDocument document);

    string? RarityName(EntityDocument document);

    string? RarityName(Rarity? rarity);

    RadianceDocument? Stone(EntityDocument document);

    string? LinkColour(EntityDocument document);

    string NameColour(EntityDocument document);

    string? HeroColour(string name);

    string? HeroFill(string name);

    string? HeroInk(string name);

    HeroDocument? HeroNamed(string name);

    string Name(EntityDocument document);

    string Name(EntityType type, int id);

    string Href(EntityDocument document);

    string Href(EntityDocument document, string? hero);

    string Href(EntityType type, int id);

    string Path(EntityDocument document);

    string? AddressedHero(EntityDocument document, string? hero);

    TooltipLink Tip(EntityDocument document, bool showIcon = false);

    string? Reading(EntityDocument document);

    MarkupString Text(string? source, IReadOnlyList<Placeholder>? tokens, IReadOnlyList<string>? tags);

    string? PlainText(string? source, IReadOnlyList<Placeholder>? tokens, IReadOnlyList<string>? tags);

    string Reading(Placeholder token, IReadOnlyList<string>? tags);

    string RichTextCss(string scope);

    IReadOnlyList<(string Label, string Value, string? Unit, string? Href, TooltipLink? Tip)> Facts(
        EntityDocument document);

    IReadOnlyList<(string Label, IReadOnlyList<Fellowship.SDK.Models.EntityReference> Targets)> Links(EntityDocument document);

    (string Href, TooltipLink? Tip)? Addresses(EntityType type, int id, bool showIcon = false);

    string? Rarity(EntityDocument document);

    IReadOnlyList<TuningRow> Tuning(EntityDocument page, IReadOnlyDictionary<string, object?>? rows);

    string? Named(Fellowship.SDK.Models.EntityReference? reference, EntityDocument page);

    /// <summary>The roll's formula with each attribute in its display name.</summary>
    string ProcFormula(Fellowship.SDK.Models.ProcRoll roll);

    /// <summary>The modifier as its op applied to its magnitude, with the backing attribute in its display name.</summary>
    string CalculationFormula(Fellowship.SDK.Models.CalculationModifier modifier);

    /// <summary>The modifier's formula with each attribute in its display name.</summary>
    string ModifierFormula(Fellowship.SDK.Models.EffectModifier modifier);

    /// <summary>The attribute or transient aggregator the modifier applies to, in its display name.</summary>
    string CalculationTarget(Fellowship.SDK.Models.CalculationModifier modifier);

    IReadOnlyList<TokenReading> Substitutions(EntityDocument document);
}

public sealed class CodexViewService(
    IEntityStoreService store,
    ICodexService codex,
    IDesignTokenService tokens,
    IChromeAssetService chrome,
    IRichTextService richText,
    IPlaceholderService placeholders) : ICodexViewService
{
    public IEntityStoreService Store => store;

    public ICodexService Codex => codex;

    public IDesignTokenService Tokens => tokens;

    public IChromeAssetService Chrome => chrome;

    [return: NotNullIfNotNull(nameof(icon))]
    public string? Icon(string? icon) => chrome.Texture(icon);

    public string? Icon(EntityDocument document) =>
        Icon(document is HeroDocument hero ? hero.Portrait : DocumentFields.Text(document, nameof(ItemDocument.Icon)));

    public string? RarityName(EntityDocument document) => Tier(document) is { } tier ? Named(tier) : null;

    public string? RarityName(Rarity? rarity) => rarity is { } tier ? Named(tier) : null;

    private string? Named(Rarity rarity) =>
        store.Settings.Rarities.FirstOrDefault(entry => entry.Tier == (int)rarity)?.Name;

    public string? LinkColour(EntityDocument document)
    {
        if (document is HeroDocument { Name: { } hero }) return HeroColour(hero);

        var tier = Tier(document);

        if (tier is { } found && RarityColour(found) is { } shade) return shade;

        return Cut(document) is { } named ? Readable(tokens.Gem(named.ToString())) : null;
    }

    private static GemType? Cut(EntityDocument document) => document switch
    {
        RadianceDocument type => type.Type,
        GemDocument gem => gem.Type,
        GemAbilityDocument augmentation => augmentation.Gem,
        _ => null,
    };

    private readonly ConcurrentDictionary<GemType, RadianceDocument?> stones = new();

    public RadianceDocument? Stone(EntityDocument document) =>
        Cut(document) is { } cut
            ? stones.GetOrAdd(cut, wanted =>
                store.Entities.OfType<RadianceDocument>().FirstOrDefault(type => type.Type == wanted))
            : null;

    private string? RarityColour(Rarity rarity) =>
        store.Settings.Rarities.FirstOrDefault(entry => entry.Tier == (int)rarity) is { } found
            ? Readable(tokens.Rarity(found.Name))
            : null;

    public string NameColour(EntityDocument document) =>
        LinkColour(document)
        ?? (PublicTypes.DisplayNameOf(document) is null
            ? tokens.Color("core.text-secondary") ?? "#909BA6"
            : tokens.Color("core.text-primary") ?? "#EAE3DB");

    public string? HeroColour(string name) => Readable(tokens.Hero(name));

    public string? HeroFill(string name) => tokens.Hero(name);

    public string? HeroInk(string name) => Ink(tokens.Hero(name));

    private readonly ConcurrentDictionary<string, HeroDocument?> heroes = new(StringComparer.OrdinalIgnoreCase);

    public HeroDocument? HeroNamed(string name) =>
        heroes.GetOrAdd(name, wanted => store.Entities
            .OfType<HeroDocument>()
            .FirstOrDefault(hero => string.Equals(hero.Name, wanted, StringComparison.OrdinalIgnoreCase)));

    public string Name(EntityDocument document) => PublicTypes.NameOf(document);

    public string Name(EntityType type, int id) =>
        store.All(type, id) is [var first, ..] ? PublicTypes.NameOf(first) : $"{PublicTypes.Noun(type)} {id}";

    public string Href(EntityDocument document) => Href(document, Reading(document));

    public string Href(EntityDocument document, string? hero) =>
        AddressedHero(document, hero) is { } addressed
            ? $"{Path(document)}?hero={Uri.EscapeDataString(addressed)}"
            : Path(document);

    public string Href(EntityType type, int id) =>
        store.All(type, id) is [var first, ..] ? Path(first) : Bare(type, id);

    public string Path(EntityDocument document) =>
        $"{Bare(EntityTypes.TypeOf(document), document.Id)}/{PublicTypes.Segment(document)}";

    public string? AddressedHero(EntityDocument document, string? hero)
    {
        if (hero is null) return null;

        var segment = PublicTypes.Segment(document);
        var named = store.All(EntityTypes.TypeOf(document), document.Id)
            .FirstOrDefault(reading => PublicTypes.Segment(reading) == segment);

        return named == document && Reading(named) == hero ? null : hero;
    }

    private static string Bare(EntityType type, int id) =>
        $"/{EntityTypes.Slug(type)}/{id.ToString(CultureInfo.InvariantCulture)}";

    public TooltipLink Tip(EntityDocument document, bool showIcon = false)
    {
        var type = EntityTypes.TypeOf(document);
        var address = PublicTypes.IsListed(type) ? "/" + CodexAddresses.Tooltip(type, document.Id) : null;

        var icon = showIcon ? true : (bool?)null;
        var hero = Reading(document);

        return new TooltipLink(address, type switch
        {
            EntityType.Ability => Body(new AbilityTooltipRequest { ShowIcon = icon, Hero = hero }),
            EntityType.Glyph => Body(new GlyphTooltipRequest { ShowIcon = icon }),
            EntityType.CompanionPet => Body(new CompanionPetTooltipRequest { ShowIcon = icon }),
            EntityType.Creature => Body(new CreatureTooltipRequest { ShowIcon = icon }),
            EntityType.Currency => Body(new CurrencyTooltipRequest { ShowIcon = icon }),
            EntityType.Dungeon => Body(new DungeonTooltipRequest { ShowIcon = icon }),
            EntityType.Effect => Body(new EffectTooltipRequest { ShowIcon = icon, Hero = hero }),
            EntityType.Gem => Body(new GemTooltipRequest { ShowIcon = icon }),
            EntityType.GemAbility => Body(new GemAbilityTooltipRequest { ShowIcon = icon }),
            EntityType.Item => Body(new ItemTooltipRequest { ShowIcon = icon, Hero = hero }),
            EntityType.LegendaryPower => Body(new LegendaryPowerTooltipRequest { ShowIcon = icon }),
            EntityType.DungeonAffix => Body(new DungeonAffixTooltipRequest { ShowIcon = icon }),
            EntityType.RelicPassive => Body(new RelicPassiveTooltipRequest { ShowIcon = icon }),
            EntityType.Mount => Body(new MountTooltipRequest { ShowIcon = icon }),
            EntityType.RelicPower => Body(new RelicPowerTooltipRequest { ShowIcon = icon }),
            EntityType.Talent => Body(new TalentTooltipRequest { ShowIcon = icon }),
            EntityType.Enchant => Body(new EnchantTooltipRequest { ShowIcon = icon, Hero = hero }),
            EntityType.Sigil => Body(new SigilTooltipRequest { ShowIcon = icon }),
            EntityType.ItemTrait => Body(new ItemTraitTooltipRequest { ShowIcon = icon }),
            EntityType.Aspect => Body(new AspectTooltipRequest { ShowIcon = icon }),
            EntityType.ProtectiveEnchant => Body(new ProtectiveEnchantTooltipRequest { ShowIcon = icon }),
            EntityType.WeaponPower => Body(new WeaponPowerTooltipRequest { ShowIcon = icon, Hero = hero }),
            _ => null,
        });
    }

    private static string? Body<TRequest>(TRequest request)
        where TRequest : class
    {
        var body = JsonSerializer.Serialize(request, CodexJson.Options);

        return body == "{}" ? null : body;
    }

    public string? Reading(EntityDocument document) =>
        store.All(EntityTypes.TypeOf(document), document.Id).Count <= 1 ? null : store.Wearer(document)?.Name;

    public MarkupString Text(string? source, IReadOnlyList<Placeholder>? tokens, IReadOnlyList<string>? tags)
    {
        if (source is null) return default;

        return new MarkupString(richText.Render(source, Resolved(tokens, tags)));
    }

    public string? PlainText(string? source, IReadOnlyList<Placeholder>? tokens, IReadOnlyList<string>? tags) =>
        source is null ? null : richText.Plain(source, Resolved(tokens, tags));

    private IReadOnlyDictionary<string, Substitution>? Resolved(
        IReadOnlyList<Placeholder>? tokens, IReadOnlyList<string>? tags) =>
        tokens is not { Count: > 0 } ? null : placeholders.Resolve(Keyed(tokens), new TooltipQuery(), null, tags);

    private static IReadOnlyDictionary<string, Placeholder> Keyed(IReadOnlyList<Placeholder> tokens)
    {
        var keyed = new Dictionary<string, Placeholder>(tokens.Count, StringComparer.Ordinal);
        foreach (var token in tokens)
        {
            if (token.Key is { } key) keyed[key] = token;
        }

        return keyed;
    }

    public string Reading(Placeholder token, IReadOnlyList<string>? tags) =>
        placeholders.Reading(token, new TooltipQuery(), null, tags).Text;

    public string RichTextCss(string scope) => richText.Css(scope);

    public IReadOnlyList<(string Label, string Value, string? Unit, string? Href, TooltipLink? Tip)> Facts(
        EntityDocument document)
    {
        var facts = new List<(string, string, string?, string?, TooltipLink?)>();

        foreach (var property in Scalars(document))
        {
            if (Excluded.Contains(property.Name) || Hidden(document, property.Name)) continue;

            var value = document is EffectDocument { CountedMaxStacks: { } counted } && property.Name == nameof(EffectDocument.MaxStacks)
                ? counted
                : property.GetValue(document);
            if (value is null) continue;

            var text = value switch
            {
                bool flag => flag ? "Yes" : "No",
                double number => Number(number),
                int number => number.ToString(CultureInfo.InvariantCulture),
                _ => value.ToString() ?? string.Empty,
            };

            if (text.Length == 0) continue;

            facts.Add((Models.FellowshipCodex.Spaced(property.Name), text, Unit(property.Name), null, null));
        }

        if (document is AbilityDocument { TargetSelection: { } selection })
        {
            facts.Add(("Target Selection", Selected(selection), null, null, null));
        }

        if (document is EffectDocument { DurationScaling: { } scaling })
        {
            var shares = string.Join(" / ", scaling.Coefficients.Select(share => $"{Number(Math.Round(share * 100, 10))}%"));

            facts.Add(("Duration", $"{shares} of {scaling.Attribute}", null, null, null));
        }

        foreach (var cap in (document as EffectDocument)?.AttributeCaps ?? [])
        {
            var most = string.Join(" / ", cap.Values.Select(share => $"{Number(Math.Round(share * 100, 10))}%"));

            facts.Add(($"Max {Models.FellowshipCodex.Spaced(cap.Attribute)}", most, null, null, null));
        }

        if (Expertise(document) is { } scaled)
        {
            facts.Add(("Expertise Multiplier",
                scaled.Count == 0 ? "None" : string.Join(", ", scaled.Select(Models.FellowshipCodex.Spaced)), null, null, null));
        }

        return facts;
    }

    private static readonly string[] ScaledThrough =
        [nameof(AbilityDocument.Grants), nameof(AbilityDocument.Applies), nameof(AbilityDocument.Parts)];

    /// <summary>
    /// The quantities of the document, and of each ability and effect it grants or applies, with an Expertise multiplier.
    /// Null where none of them states one.
    /// </summary>
    private IReadOnlyList<string>? Expertise(EntityDocument document)
    {
        var seen = new HashSet<(EntityType, int)> { (EntityTypes.TypeOf(document), document.Id) };
        var scaled = new List<string>();
        var stated = false;

        void Visit(EntityDocument held)
        {
            var own = held switch
            {
                EffectDocument effect => effect.ExpertiseScaling,
                AbilityDocument ability => ability.ExpertiseScaling,
                _ => null,
            };

            stated |= own is not null;
            scaled.AddRange(own ?? []);

            if (held is EffectDocument) return;

            foreach (var target in ScaledThrough
                .Select(name => held.GetType().GetProperty(name)?.GetValue(held))
                .SelectMany(value => value switch
                {
                    Fellowship.SDK.Models.EntityReference one => [one],
                    IReadOnlyList<Fellowship.SDK.Models.EntityReference> many => many,
                    _ => (IReadOnlyList<Fellowship.SDK.Models.EntityReference>)[],
                }))
            {
                if (!seen.Add((target.Type, target.Id))) continue;

                foreach (var reading in store.All(target.Type, target.Id)) Visit(reading);
            }
        }

        Visit(document);

        return stated ? [.. scaled.Distinct(StringComparer.Ordinal)] : null;
    }

    private string Selected(Fellowship.SDK.Models.TargetSelection selection)
    {
        var parts = new List<string> { Models.FellowshipCodex.Spaced(selection.Type) };

        if (selection.ThreatMode is { } mode) parts.Add(Models.FellowshipCodex.Spaced(mode));
        if (selection.HealthOrder is { } order) parts.Add(Models.FellowshipCodex.Spaced(order));
        if (selection.PreferredRole is { } role) parts.Add($"prefers {role}");
        if (selection.PreferredTags is { Count: > 0 } wanted) parts.Add($"prefers {string.Join(", ", wanted)}");
        if (selection.AvoidedTags is { Count: > 0 } avoided) parts.Add($"avoids {string.Join(", ", avoided)}");

        if (selection is { MinNumberOfTargets: { } low, MaxNumberOfTargets: { } high })
        {
            parts.Add(low == high ? $"{Number(low)} {(low == 1 ? "target" : "targets")}" : $"{Number(low)} to {Number(high)} targets");
        }

        if (selection.Blueprint is { } blueprint) parts.Add(blueprint);

        return string.Join(", ", parts);
    }

    private static readonly string[] LinkProperties =
    [
        nameof(AbilityDocument.Grants), nameof(AbilityDocument.Applies), nameof(AbilityDocument.Parts), nameof(EffectDocument.Siblings), nameof(AbilityDocument.PartOf),
        nameof(EffectDocument.AppliedBy), nameof(AbilityDocument.ParentClass), nameof(AbilityDocument.NamedAfter),
        nameof(AbilityDocument.AdditionalAbilities), nameof(AbilityDocument.Replaces), nameof(AbilityDocument.TriggeredBy),
        nameof(AbilityDocument.SubcastOf),
    ];

    private static readonly ConcurrentDictionary<Type, PropertyInfo[]> LinksByType = new();

    public IReadOnlyList<(string Label, IReadOnlyList<Fellowship.SDK.Models.EntityReference> Targets)> Links(
        EntityDocument document) =>
    [
        .. LinksByType.GetOrAdd(document.GetType(), type =>
            [
                .. LinkProperties
                    .Select(name => type.GetProperty(name, BindingFlags.Public | BindingFlags.Instance))
                    .OfType<PropertyInfo>(),
            ])
            .Select(property => (
                Label: Models.FellowshipCodex.Spaced(property.Name),
                Targets: property.GetValue(document) switch
                {
                    Fellowship.SDK.Models.EntityReference one => [one],
                    IReadOnlyList<Fellowship.SDK.Models.EntityReference> many => many,
                    _ => (IReadOnlyList<Fellowship.SDK.Models.EntityReference>)[],
                }))
            .Where(link => link.Targets.Count > 0),
    ];

    public (string Href, TooltipLink? Tip)? Addresses(EntityType type, int id, bool showIcon = false) =>
        store.All(type, id) is { Count: > 0 } readings
            ? (Href(type, id), Tip(readings[0], showIcon))
            : null;

    private static readonly ConcurrentDictionary<Type, PropertyInfo[]> ScalarsByType = new();

    private static PropertyInfo[] Scalars(EntityDocument document) =>
        ScalarsByType.GetOrAdd(document.GetType(), type =>
        [
            .. type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Where(p => IsScalar(Nullable.GetUnderlyingType(p.PropertyType) ?? p.PropertyType)),
        ]);

    private static bool IsScalar(Type type) =>
        type == typeof(string) || type.IsPrimitive || type == typeof(decimal) || type.IsEnum;

    private static readonly HashSet<string> Excluded = new(StringComparer.Ordinal)
    {
        nameof(EntityDocument.Id), nameof(EntityDocument.Name), nameof(EntityDocument.NoKnownSource),
        nameof(AbilityDocument.Description), nameof(ItemDocument.Icon), nameof(RadianceDocument.OverflowDescription),
        nameof(DungeonDocument.Background), nameof(EffectDocument.CountedMaxStacks),
    };

    private static bool Hidden(EntityDocument document, string property) => document switch
    {
        CreatureDocument => property is nameof(CreatureDocument.Health)
            or nameof(CreatureDocument.Armor) or nameof(CreatureDocument.Resist)
            or nameof(CreatureDocument.Intellect) or nameof(CreatureDocument.Strength)
            or nameof(CreatureDocument.Agility),
        RadianceDocument => property == nameof(RadianceDocument.Attribute),
        ItemDocument => property is nameof(ItemDocument.Rarity) or nameof(ItemDocument.Rarities)
            or nameof(ItemDocument.RuleSet) or nameof(ItemDocument.AttunementTree),
        CurrencyDocument => property == nameof(CurrencyDocument.Rarity),
        MountDocument => property == nameof(MountDocument.Rarity),
        AugmentationDocument => property == nameof(AugmentationDocument.CategoryTag),
        GemDocument => property == nameof(GemDocument.Rarity),
        HeroDocument => property is nameof(HeroDocument.Title) or nameof(HeroDocument.Color)
            or nameof(HeroDocument.Biography) or nameof(HeroDocument.Playstyle)
            or nameof(HeroDocument.SpiritAbility) or nameof(HeroDocument.Portrait)
            or nameof(HeroDocument.RoleIcon) or nameof(HeroDocument.RoleOrdinal)
            or nameof(HeroDocument.OverallDifficultyStars),
        _ => false,
    };

    private static string? Unit(string property) => property switch
    {
        nameof(AbilityDocument.CastTime) or nameof(AbilityDocument.ChannelTime) or nameof(AbilityDocument.ChannelTick)
            or nameof(AbilityDocument.Cooldown) or nameof(AbilityDocument.Duration) or nameof(AbilityDocument.Period)
            or nameof(DungeonDocument.QualifierTime) => "s",
        _ => null,
    };

    public string? Rarity(EntityDocument document)
    {
        Rarity? tier = document switch
        {
            ItemDocument { Rarity: { } value } => value,
            CurrencyDocument { Rarity: { } coin } => coin,
            MountDocument { Rarity: { } mount } => mount,
            GemDocument gem => gem.Rarity,
            _ => null,
        };

        if (tier is not { } found) return null;

        var entry = store.Settings.Rarities.FirstOrDefault(r => r.Tier == (int)found);

        return entry is null ? found.ToString() : document is GemDocument ? entry.GemDisplayName : entry.DisplayName;
    }

    public IReadOnlyList<TuningRow> Tuning(EntityDocument page, IReadOnlyDictionary<string, object?>? rows)
    {
        if (rows is not { Count: > 0 } || page.Tuning is not { } references) return [];

        var listed = new List<TuningRow>(rows.Count);

        foreach (var (key, raw) in rows)
        {
            if (!references.TryGetValue(key, out var reference) || reference.Name.Length == 0) continue;
            if (Numeric(raw) is { } number && Fellowship.SDK.Models.ModifierOps.Unchanged(reference.Op, number)) continue;

            var parts = new List<string>(3);

            if (Named(reference.Owner, page) is { } owner) parts.Add(owner);
            if (Named(reference.Talent, page) is { } talent && !parts.Contains(talent)) parts.Add(talent);

            var shared = references.Values.Any(other =>
                other.Name != reference.Name && other.Attribute == reference.Attribute);

            parts.Add(reference.Attribute is { } attribute && !shared ? Spaced(attribute) : Spaced(Renamed(reference.Name)));

            var label = string.Join(" / ", parts);
            var value = reference.Op is { } op && Numeric(raw) is { } magnitude
                ? Modifier(op, magnitude, reference.Percent is true)
                : Constant(raw);

            if (listed.Any(other => other.Label == label && other.Value == value)) continue;

            listed.Add(new TuningRow(label, value, value == Absent));
        }

        return listed;
    }

    public string ProcFormula(Fellowship.SDK.Models.ProcRoll roll)
    {
        var text = roll.Formula;

        foreach (var attribute in roll.ScalesOff.OrderByDescending(attribute => attribute.Length))
        {
            text = text.Replace(attribute, store.StatName(attribute), StringComparison.Ordinal);
        }

        return text;
    }

    public string ModifierFormula(Fellowship.SDK.Models.EffectModifier modifier)
    {
        var text = modifier.Formula ?? string.Empty;

        foreach (var attribute in (modifier.ScalesOff ?? []).OrderByDescending(attribute => attribute.Length))
        {
            text = text.Replace(attribute, store.StatName(attribute), StringComparison.Ordinal);
        }

        return text;
    }

    public string CalculationFormula(Fellowship.SDK.Models.CalculationModifier modifier)
    {
        var backing = store.StatName(modifier.BackingAttribute);
        var read = modifier.PreMultiplyAdditiveValue switch
        {
            0 => backing,
            < 0 => $"({backing} − {CodexView.Number(-modifier.PreMultiplyAdditiveValue)})",
            _ => $"({backing} + {CodexView.Number(modifier.PreMultiplyAdditiveValue)})",
        };
        var scaled = modifier.CoefficientCurve is not null
            ? $"{CodexView.Number(modifier.Coefficient)} × {modifier.Row} × {read}"
            : modifier.Coefficient == 1 ? read : $"{CodexView.Number(modifier.Coefficient)} × {read}";
        var magnitude = modifier.PostMultiplyAdditiveValue switch
        {
            0 => scaled,
            < 0 => $"{scaled} − {CodexView.Number(-modifier.PostMultiplyAdditiveValue)}",
            _ => $"{scaled} + {CodexView.Number(modifier.PostMultiplyAdditiveValue)}",
        };
        var whose = modifier.BackingSource == "Target" ? " (target's)" : "";

        return modifier.Op switch
        {
            "Multiplicitive" or "MultiplyCompound" => $"× ({magnitude}){whose}",
            "Division" => $"÷ ({magnitude}){whose}",
            "Override" => $"= {magnitude}{whose}",
            _ => $"+ {magnitude}{whose}",
        };
    }

    public string CalculationTarget(Fellowship.SDK.Models.CalculationModifier modifier) =>
        modifier.Attribute is { } attribute
            ? store.StatName(attribute)
            : FellowshipCodex.Spaced(modifier.Transient![(modifier.Transient!.LastIndexOf('.') + 1)..]);

    public string? Named(Fellowship.SDK.Models.EntityReference? reference, EntityDocument page)
    {
        if (reference is null || (reference.Type == EntityTypes.TypeOf(page) && reference.Id == page.Id)) return null;

        var name = store.All(reference.Type, reference.Id) is { Count: > 0 } found ? PublicTypes.DisplayNameOf(found[0]) : null;

        return name == page.Name ? null : name;
    }

    private static string Spaced(string knob) => Models.FellowshipCodex.Spaced(knob.Replace('_', ' '));

    private static double? Numeric(object? raw) => raw switch
    {
        double number => number,
        JsonElement { ValueKind: JsonValueKind.Number } element => element.GetDouble(),
        _ => null,
    };

    private string Renamed(string segment)
    {
        if (store.StatDisplay(segment)?.DisplayName is { Length: > 0 } named) return named;

        var words = Words(segment);
        var built = new StringBuilder(segment.Length + 8);

        for (var at = 0; at < words.Length; at++)
        {
            string? printed = null;
            var run = words.Length;

            for (; run > at; run--)
            {
                if (stats.TryGetValue(string.Concat(words[at..run]), out printed)) break;
            }

            if (printed is not null)
            {
                built.Append(printed);
                at = run - 1;
                continue;
            }

            built.Append(words[at]);
        }

        return built.ToString();
    }

    private static string[] Words(string segment)
    {
        var words = new List<string>();
        var start = 0;

        for (var at = 1; at <= segment.Length; at++)
        {
            if (at < segment.Length && !(char.IsUpper(segment[at]) && !char.IsUpper(segment[at - 1]))) continue;

            words.Add(segment[start..at]);
            start = at;
        }

        return [.. words];
    }

    private readonly IReadOnlyDictionary<string, string> stats = store.Settings.StatCalculation.Attributes
        .Where(row => row.Value.DisplayName is { Length: > 0 } printed &&
            !printed.Replace(" ", string.Empty, StringComparison.Ordinal)
                .Contains(row.Key, StringComparison.OrdinalIgnoreCase))
        .ToDictionary(row => row.Key, row => row.Value.DisplayName!, StringComparer.Ordinal);

    public IReadOnlyList<TokenReading> Substitutions(EntityDocument document)
    {
        var tokens = PlaceholdersOf(document);
        var read = new List<TokenReading>(tokens.Count);

        foreach (var token in tokens)
        {
            var (reading, resolved) = Reads(token);

            read.Add(new TokenReading(read.Count + 1, reading, resolved));
        }

        return read;
    }

    private (string Reading, bool Resolved) Reads(Placeholder token)
    {
        if (token.Text is { } word) return (word, true);

        if (token.Coefficient is { } coefficient)
        {
            var share = ((decimal)coefficient * 100m).Normalize().ToString(CultureInfo.InvariantCulture);

            var of = token.Attribute switch
            {
                null => "the attribute the row captures",
                Relative => "whichever primary stat the hero uses",
                { } attribute => store.StatName(attribute),
            };

            return ($"{share}% of {of}", true);
        }

        if (token.Value is { } value)
        {
            if (token.Format == Excess)
            {
                var excess = (decimal)value - 1m;
                var printed = (excess * 100m).Normalize().ToString(CultureInfo.InvariantCulture) + "%";

                return (excess < 0 ? printed : "+" + printed, true);
            }

            if (token.Format == Removed)
            {
                var removed = 1m - (decimal)value;

                return ((removed * 100m).Normalize().ToString(CultureInfo.InvariantCulture) + "%", true);
            }

            if (token.Percent == true || token.Format == Share)
            {
                var share = token.Multiplies == true ? (decimal)value - 1m : (decimal)value;

                return ((share * 100m).Normalize().ToString(CultureInfo.InvariantCulture) + "%", true);
            }

            var number = Number(value);

            return (token.Unit is { } unit ? $"{number} {unit}" : number, true);
        }

        var unresolved = PlaceholderService.Unresolved(token);

        return (unresolved.Title ?? unresolved.Text, false);
    }

    private const string Relative = "PrimaryAttribute";

    private const string Share = "percent";

    private const string Excess = "delta";

    private const string Removed = "reduction";
}
