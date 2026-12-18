using System.Reflection;
using System.Text.Json.Serialization;
using FellowshipExtractor.Output;
using FellowshipExtractor.Textures;

namespace FellowshipExtractor.Extraction;

public static class ExportRun
{
    public static IReadOnlySet<string> Branches(IEnumerable<TagRecord> tags)
    {
        var branches = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var tag in tags)
        {
            var segments = tag.Name.Split('.');
            for (var at = 1; at < segments.Length; at++)
            {
                branches.Add(string.Join('.', segments[..at]));
            }
        }

        return branches;
    }

    private static readonly PropertyInfo[] Content =
    [
        .. typeof(Entity).GetProperties()
            .Where(p => p.Name is not (nameof(Entity.Table) or nameof(Entity.NetId) or nameof(Entity.Name)
                or nameof(Entity.Type)))
            .Where(p => p.GetCustomAttribute<JsonIgnoreAttribute>() is null),
    ];

    private static bool HasContent(Entity entity) => Array.Exists(Content, p => p.GetValue(entity) is not null);

    private static readonly string[] NullMembers = ["Invalid", "None"];

    private const string UngrantedPower = "a power no item grants";

    private static bool NullMember(Entity entity) =>
        entity.Name is { } name &&
        Array.Exists(NullMembers, leaf => name.EndsWith($".{leaf}", StringComparison.OrdinalIgnoreCase)) &&
        !HasContent(entity);

    public static string? NotWritten(Entity entity, IReadOnlySet<string> branches)
    {
        if (NullMember(entity)) return "a null enum member";

        if (entity.Type is null) return "no type";

        if (entity.Name is { } name && branches.Contains(name) && !HasContent(entity)) return "empty branch";

        if (entity.Type is EntityType.Creature && !HasContent(entity)) return "a creature carrying nothing";

        return null;
    }

    /// <returns>The game's project version.</returns>
    public static async Task<string> RunAsync(ExtractorOptions options, IExportTarget target)
    {
        var provider = await ProviderFactory.CreateAsync(options);
        var resolver = new EntityResolver(provider);

        Console.WriteLine(
            $"presentation index: {resolver.Presentation.RowCount} rows across {resolver.Presentation.TableCount} tables, " +
            $"{resolver.Presentation.AdditionalAssetCount} additional abilities");
        Console.WriteLine($"tuning constants:   {resolver.ConstantCount} keys");
        Console.WriteLine(
            $"granted abilities:  {resolver.Mappings.RowCount} mappings naming " +
            $"{resolver.Mappings.GrantedCount} augmentations");
        Console.WriteLine($"hero names:         {resolver.Heroes.Count}");
        var profiles = resolver.Heroes.Profiles.ToArray();
        Console.WriteLine(
            $"hero prose:         {profiles.Count(hero => hero.Title is not null)} of {profiles.Length} titled, " +
            $"{profiles.Count(hero => hero.Biography is not null)} with a biography, " +
            $"{profiles.Count(hero => hero.Playstyle is not null)} with a playstyle, " +
            $"{profiles.Count(hero => hero.SpiritAbility is not null)} with a spirit ability");
        Console.WriteLine($"fixed hero items:   {resolver.HeroItems.Count} rows");
        Console.WriteLine($"talents:            {resolver.Talents.Count} across {resolver.Talents.HeroCount} trees");
        Console.WriteLine(
            $"gems:               {resolver.Gems.TypeCount} types, {resolver.Gems.SizeCount} sizes, " +
            $"{resolver.Gems.NodeCount} gem nodes, {resolver.Gems.ReplacementCount} superseded");
        Console.WriteLine(
            $"item augmentations:        {resolver.AugmentationRows.Count} rows, {resolver.AugmentationRows.BoundRuns} of " +
            $"{resolver.AugmentationRows.TotalRuns} rank runs bound to a curve");
        Console.WriteLine(
            $"stat enchants:      {resolver.Enchants.Count} augmentations named per hero, power by item level from " +
            $"{StatEnchants.PowerKey}");
        Console.WriteLine(
            $"item rule sets:     {resolver.RuleSets.Disabled} item definitions disabled in game, " +
            $"{resolver.RarityDrops.Dropping.Count} rarities {resolver.RarityDrops.Table} gives a drop chance");
        Console.WriteLine(
            $"hero dynamic text:  {resolver.DynamicText.SentenceCount} sentences across " +
            $"{resolver.DynamicText.RowCount} row keys, {resolver.DynamicText.Substituted} tokens substituted, " +
            $"left literal: {Literal(resolver.DynamicText.Literal)}");

        foreach (var table in resolver.DynamicText.Unresolved)
        {
            Console.WriteLine(
                $"  {table} declares the dynamic text row structure but is not a " +
                "DT_DynamicText_Hero_<codename> table the roster can key");
        }
        Console.WriteLine(
            $"dungeons:           {resolver.Dungeons.Count} named, {resolver.Locations.Dungeons} with a map, " +
            $"{resolver.Locations.Maps} umaps read, {resolver.Locations.Placed} creatures placed, " +
            $"{resolver.Locations.PlacedByFolder} of them by the folder they live in, " +
            $"{resolver.Locations.Unplaced} placed in none");
        Console.WriteLine(
            $"modifiers:          {resolver.Modifiers.Count} rows across {resolver.Modifiers.TableCount} tables, " +
            $"{resolver.Modifiers.WithIcon} with an icon");
        Console.WriteLine(
            $"progression items:  {resolver.Progression.Count} rows across {resolver.Progression.TableCount} tables");
        Console.WriteLine(
            $"customizations:     {resolver.Customizations.Count} rows across " +
            $"{resolver.Customizations.TableCount} tables, {resolver.Customizations.Unnamed} naming nothing");

        foreach (var (kind, source) in resolver.Customizations.NameSourceByKind)
        {
            Console.WriteLine(
                $"  {kind}: {resolver.Customizations.RowsByKind[kind]} rows named from {source}");
        }
        Console.WriteLine(
            $"localized strings:  {resolver.Localized.Count} in {resolver.Localized.Culture}, " +
            $"{resolver.Localized.Contested.Count} keys two namespaces disagree on");
        Console.WriteLine($"calculation presets:{resolver.PresetCount} rows carrying a default spread");
        Console.WriteLine(
            $"settings:           {resolver.Settings.Heroes.Count} heroes, {resolver.Settings.Rarities.Count} " +
            $"rarities, {resolver.Settings.PrintFormats.Count} print formats, " +
            $"{resolver.Settings.Colors.Count} colours, {resolver.Settings.TextStyles.Count} text styles, " +
            $"{resolver.Settings.SlotIcons.Count} slot glyphs, " +
            $"{resolver.Settings.MaxTempers.Count} tempering ladders, " +
            $"{resolver.Settings.AbilityCategories.Count} ability categories");
        Console.WriteLine(
            $"item power:         {resolver.Settings.Items.PowerPotential.ScorePerGemType.Count} gem tiers " +
            $"and {resolver.Settings.Items.ItemGemPowers.Count} slots scored, item level to " +
            $"{resolver.Settings.Items.MaxItemLevel} in steps of " +
            $"{resolver.Settings.Items.ItemLevelsPerUpgrade}");

        var icons = new IconImages(
            provider, resolver.Collections.Renders, RarityImages.Ladder(resolver.Settings));

        int written = 0, withIcon = 0, withText = 0, scanned = 0;

        var keys = new HashSet<string>(StringComparer.Ordinal);
        var dropped = new SortedDictionary<string, int>(StringComparer.Ordinal);

        var iconless = new SortedDictionary<string, int>(StringComparer.Ordinal);

        var branches = Branches(resolver.Tags);
        var resolved = new List<Entity>();

        foreach (var tag in resolver.Tags)
        {
            foreach (var record in resolver.Resolve(tag, icons.Writer))
            {
                if (NotWritten(record, branches) is { } reason)
                {
                    dropped[reason] = dropped.GetValueOrDefault(reason) + 1;
                    continue;
                }

                if (record is not { Table: not null, NetId: not null })
                {
                    throw new InvalidOperationException(
                        $"{record.Name} reached the export without a table or a net id. Every row " +
                        "resolved from a tag carries both.");
                }

                var hero = record.Heroes is { Count: 1 } only ? only[0] : null;
                var key = $"{record.Type}/{record.NetId}/{record.ArmorType}/{record.PrimaryStat}/{hero}";
                if (!keys.Add(key))
                {
                    throw new InvalidOperationException(
                        $"Two entries share the key {key}. Expansion has produced entries that differ in " +
                        "something other than armor type, primary stat and hero.");
                }

                resolved.Add(record);

                if (record.Icon is not null) withIcon++;
                if (record.DisplayName is not null) withText++;

                if (record is { DisplayName: not null, Icon: null, Table: { } table })
                {
                    iconless[table] = iconless.GetValueOrDefault(table) + 1;
                }
            }

            await icons.FlushAsync(target, default);

            scanned++;
            if (scanned % 500 == 0) Console.WriteLine($"  {scanned} of {resolver.Tags.Count}...");
        }

        var granted = resolved.Select(record => record.GrantsId).OfType<int>().ToHashSet();
        var ungranted = resolved
            .Where(record => record.Type is EntityType.RelicPower or EntityType.RelicPassive or EntityType.WeaponPower &&
                             !granted.Contains(record.NetId!.Value))
            .ToArray();

        if (ungranted.Length > 0)
        {
            resolved.RemoveAll(ungranted.Contains);
            dropped[UngrantedPower] = ungranted.Length;

            Console.WriteLine(
                $"  {ungranted.Length} powers no item grants: " +
                string.Join(", ", ungranted.Select(power => $"{power.NetId} {power.DisplayName ?? power.Name}")));
        }

        var shared = resolver.Gains.Shared(resolved);

        var types = shared
            .GroupBy(row => (Table: row.Table!, NetId: row.NetId!.Value))
            .ToDictionary(group => group.Key, group => group.First().Type);

        var names = new Dictionary<(EntityType Type, int Id), string>();
        var namesByStat = new Dictionary<(EntityType Type, int Id, string Stat), string>();

        foreach (var record in shared)
        {
            if (record.Type is not { } type) continue;
            if (DocumentProjection.Name(record) is not { } named) continue;

            names.TryAdd((type, record.NetId!.Value), named);

            if (record.PrimaryStat is { } stat) namesByStat.TryAdd((type, record.NetId!.Value, stat), named);

            if (DocumentProjection.Implied(record) is { } implied && implied.Name is { } borne)
            {
                names.TryAdd((EntityTypes.TypeOf(implied), implied.Id), borne);
            }
        }

        var folded = AdditionalAbilities.Fold(shared, resolver.Presentation);
        var powered = AugmentationPowers.Fold(folded);

        var unchanged = new DocumentProjection.References(
            (table, netId) => types.GetValueOrDefault((table, netId)),
            (type, id) => names.GetValueOrDefault((type, id)),
            powered.Redirects,
            namesByStat);

        var roles = new EffectRoles(shared, resolver.Heroes.Codenames);

        var exported = shared
            .Where(entity => entity is { Type: EntityType.Ability or EntityType.Effect, Name: not null })
            .Select(entity => resolver.PackageOf(entity.Name!))
            .OfType<string>()
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var modifiers = new ModifierIndex(
            shared, entity => roles.PartOf(entity.Name), namers: resolver.RowNamers, exported: exported);

        foreach (var (row, source) in modifiers.ForeignRows)
        {
            Console.WriteLine(
                $"  {row} left out of {source}: only {string.Join(", ", resolver.RowNamers[row])} names it");
        }
        var changes = new ChangeIndex(shared, modifiers, unchanged);
        var linked = unchanged.With(changes);
        var marked = SpiritAbilityReferences.Mark(SlottedNames.Mark(CountedStacks.Mark(powered.Entities), resolver.Owners.Slotted));
        var references = linked.With(DocumentProjection.Links(marked, linked, roles));

        var projected = marked
            .Select(record => (Record: record, Document: DocumentProjection.From(record, references.For(record.PrimaryStat), roles)))
            .ToArray();

        Fellowship.SDK.Documents.EntityDocument[] all =
        [
            .. projected.Select(pair => pair.Document),
            .. projected.Select(pair => DocumentProjection.Implied(pair.Record)).OfType<Fellowship.SDK.Documents.EntityDocument>(),
        ];

        var unreachable = Reachability.Unreachable(all);
        var origins = Origins.Of(all);
        var rooted = references.With(origins).With(Appliers.Of(all));

        Console.WriteLine(
            $"  {origins.Count} abilities, effects and talents " +
            "traced to the hero, creature or other entity they are reached from: " +
            string.Join(", ", origins
                .GroupBy(pair => pair.Key.Type)
                .Select(group => $"{group.Count()} {group.Key}")));

        Console.WriteLine(
            $"  {unreachable.Count} creatures, abilities and effects no enabled source reaches: " +
            string.Join(", ", unreachable.GroupBy(key => key.Type).Select(group => $"{group.Count()} {group.Key}")));

        var grantedByUnplacedTraits = resolver.AugmentationRows.All
            .Where(row => string.IsNullOrEmpty(row.CategoryTag) && row.AugmentationPath is not null)
            .SelectMany(row => resolver.Owners.GrantedBy(AbilityPresentationIndex.AssetName(row.AugmentationPath!)))
            .Select(AbilityPresentationIndex.AssetName)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var sourceless = Reachability.Sourceless(
            all,
            marked
                .Where(record => record.Type is EntityType.Ability or EntityType.Effect &&
                                 grantedByUnplacedTraits.Contains(record.Name))
                .Select(record => (record.Type!.Value, record.NetId!.Value)),
            origins);

        Console.WriteLine(
            $"  {sourceless.Count} abilities and effects reached only from an item trait with no category: " +
            string.Join(", ", sourceless.GroupBy(key => key.Type).Select(group => $"{group.Count()} {group.Key}")));

        foreach (var (record, document) in projected)
        {
            var key = (EntityTypes.TypeOf(document), document.Id);

            await target.WriteDocumentAsync(
                DocumentProjection.From(
                    record with
                    {
                        EnabledInGame = unreachable.Contains(key) ? false : record.EnabledInGame,
                        NoKnownSource = sourceless.Contains(key) ? true : null,
                    },
                    rooted.For(record.PrimaryStat),
                    roles),
                default);
            written++;

            if (DocumentProjection.Implied(record, rooted.For(record.PrimaryStat)) is { } implied)
            {
                await target.WriteDocumentAsync(implied, default);
                written++;
            }
        }

        var chrome = await ChromeTextures.WriteAsync(provider, resolver.Settings, target, default);

        await target.WriteSettingsAsync(
            resolver.Settings.ToFile(icons.Writer) with { BuildDate = GameBuild.Date(options) }, default);

        Console.WriteLine($"\nwrote {written} documents from {resolved.Count} entities across {scanned} tags");
        Console.WriteLine($"  {withText} entities with a display name, {withIcon} with an icon");
        Console.WriteLine(
            $"  {folded.Count(record => record.AdditionalAbilities is not null)} abilities listing abilities under " +
            "AdditionalGameplayAbilityAssets");
        Console.WriteLine($"  {powered.Redirects.Count} augmentation powers folded into the augmentation granting them");
        Console.WriteLine(
            $"  {marked.Count(record => record.NamedAfter is not null)} unslotted abilities named after the ability " +
            "a hero's ability set slots under the same name");
        foreach (var hero in marked.Where(record => record.SpiritAbilityReferences is not null))
        {
            Console.WriteLine(
                $"  {DocumentProjection.Name(hero)}'s spirit ability names " +
                string.Join(", ", hero.SpiritAbilityReferences!
                    .Select(references.At)
                    .Select(reference => $"{reference?.Name} ({reference?.Type} {reference?.Id})")));
        }
        Console.WriteLine(
            $"  {changes.Changes} changes from {changes.Sources} talents and legendary powers to {changes.Targets} " +
            "abilities and effects");
        Console.WriteLine(
            $"  {modifiers.ReachedRows} talent rows from the abilities and effects linked to a talent or legendary " +
            $"power, {modifiers.ScopedRows} under the talent name of one of its rows");
        foreach (var (reason, count) in changes.Unprojected().OrderByDescending(entry => entry.Value))
        {
            Console.WriteLine($"    {count} records not projected: {reason}");

            if (changes.Ungranted.GetValueOrDefault(reason) is { } tags)
            {
                Console.WriteLine($"      {tags.Count} tags, such as {string.Join(", ", tags.Take(4))}");
            }
        }
        Console.WriteLine($"  {resolver.Superseded} tag ids superseded by a later id for the same name");
        Console.WriteLine(
            $"  {roles.Parts} effects named as part of one of {roles.Abilities} tagged abilities, " +
            $"{roles.Roles} of them carrying a role, {roles.Withheld} withheld for naming a hero");
        if (dropped.Count > 0)
        {
            Console.WriteLine(
                $"  {dropped.Values.Sum()} entries dropped: " +
                string.Join(", ", dropped.Select(entry => $"{entry.Key} {entry.Value}")));
        }
        Console.WriteLine(
            $"  {icons.Count} entity icon images and {chrome} chrome images written, " +
            $"{icons.Composed} of the icons composed against a rarity colour");
        Console.WriteLine(
            $"  {resolver.Lore.Count} mounts whose lore the localization table keys by their own tag: " +
            string.Join(", ", resolver.Lore.KeyByTag.Select(entry => $"{entry.Key} from {entry.Value}")));
        Console.WriteLine(
            $"  {resolver.NamesInherited} names inherited from the entity that applies them, " +
            $"{resolver.NamesContested} withheld because two entities that apply them disagree");
        Console.WriteLine(
            $"  {resolver.EffectNames.Widened} effects reached for a name and {resolver.EffectIcons.Widened} " +
            $"for an icon only through the applier scan, {resolver.EffectNames.Unpackaged} named tags carrying " +
            "no package to scan");
        Console.WriteLine(
            $"  {resolver.IconsInherited} icons inherited from the entity that applies them, " +
            $"{resolver.IconsContested} withheld because two entities that apply them disagree");
        Console.WriteLine(
            $"  {iconless.Values.Sum()} named entries still with no icon: " +
            string.Join(", ", iconless.Select(entry => $"{entry.Key} {entry.Value}")));
        Console.WriteLine(
            $"  {resolver.CreatureStats.Namespaces} creature tuning namespaces, " +
            $"{resolver.CreatureStats.Healthless} creatures resolving neither health row");

        Console.WriteLine(
            $"  {resolver.Leagues.Count} leagues covering difficulty 1 to {resolver.Leagues.Ceiling}, " +
            $"{resolver.Leagues.Unreached.Count} rows of a kind no game finder mode reaches " +
            $"({string.Join(", ", resolver.Leagues.Unreached)}), " +
            $"{resolver.StatedCoefficients} coefficients stated outside a description, " +
            $"{resolver.NamespaceFromBindings} namespaces taken from the rows an entity binds");
        Console.WriteLine(
            $"  {resolver.NamespaceSupplied} tuning rows supplied by namespace that no asset names, " +
            $"{resolver.NamespaceCorroborated} named fields an applied effect binds to the value the row declares");
        Console.WriteLine(
            $"  {resolver.TalentTagsByName.Count} granted talent tags whose namespace is the talent name below a " +
            $"path other than the tag's: {string.Join(", ", resolver.TalentTagsByName)}");
        Console.WriteLine(
            $"  {resolver.DeclaredByBlueprint} tokens bound by the ability's ResolveDynamicTextFloat, " +
            $"{resolver.AnsweredByOtherAbility} by the ResolveDynamicTextFloat of the other ability they name, " +
            $"{resolver.NamedByToken} by the quantity their name states, " +
            $"{resolver.SynthesizedFromModifier} from the sole modifier their description leaves undeclared, " +
            $"{resolver.StatedByNativeLink} by a stated link to the row native code reads, " +
            $"{resolver.StatedAtEveryRank} stated at every rank by their ShowAllLevels, " +
            $"{resolver.PrintedAsReduction} printed as the share their multiplier removes");
        Console.WriteLine(
            $"  {resolver.ModifiersRead} effect modifier magnitudes read");

        var generations = resolver.Gains.Totals;

        Console.WriteLine(
            $"  {resolver.Gains.Generations} resource generations found while walking the graphs, counting one " +
            "visit per walk of a body, written as " +
            $"{generations.Entries} entries over {generations.Documents} documents: " +
            $"{generations.Amounts} stating an amount, {generations.Shares} a share of the pool ceiling, " +
            $"{generations.Filled} both, {generations.Amountless} neither");

        foreach (var (reason, count) in resolver.Gains.Dropped)
        {
            Console.WriteLine($"    {count} dropped because {reason}");
        }

        foreach (var ceiling in resolver.Gains.RuntimeCeilings()) Console.WriteLine($"    {ceiling}");

        Console.WriteLine(
            $"  every hero carries a ceiling row for {string.Join(", ", resolver.Pools.Universal)}, " +
            "so one hero's noun for one of those names it for all");

        Console.WriteLine("  the names the shipped sentences print each resource channel under:");

        foreach (var named in resolver.ResourceNames.Lines()) Console.WriteLine($"    {named}");
        foreach (var contested in resolver.ResourceNames.Contested()) Console.WriteLine($"    {contested}");
        foreach (var unnamed in resolver.ResourceNames.Unnamed()) Console.WriteLine($"    {unnamed}");

        if (resolver.Gains.Frames.Count > 0)
        {
            Console.WriteLine(
                $"  the {resolver.Gains.Frames.Count} distinct bytecode frames a generation was dropped for " +
                "naming with no number:");

            foreach (var frame in resolver.Gains.Frames) Console.WriteLine($"    {frame}");
        }

        Console.WriteLine(
            $"  {resolver.DurationsFromSetByCaller} of {resolver.SetByCallerDurationsScanned} durations the " +
            "applier sets by caller recovered from its bytecode");

        foreach (var recovered in resolver.SetByCallerDurationsRecovered)
        {
            Console.WriteLine($"    {recovered}");
        }

        Console.WriteLine(
            $"  {resolver.AoeActorRadiiRecovered.Count} effect radii read from the AoeRadius an ability graph sets on " +
            "the AoE actor with the effect's spec");

        foreach (var recovered in resolver.AoeActorRadiiRecovered.Order(StringComparer.Ordinal))
        {
            Console.WriteLine($"    {recovered}");
        }

        foreach (var unread in resolver.AoeRadii.Unread.Distinct(StringComparer.Ordinal))
        {
            Console.WriteLine($"    unread: {unread}");
        }

        Console.WriteLine(
            $"  {resolver.Falloffs.Thresholds} of {resolver.Falloffs.Calls} multi-target damage falloff calls read " +
            $"a threshold, {resolver.Falloffs.ReachedThresholds} of them in a spawned actor or a granted ability, " +
            $"{resolver.Falloffs.EffectsVerified} tied to the one effect reading the scaler's tag, " +
            $"{resolver.Falloffs.EffectsAmbiguous} read by several; {resolver.Falloffs.Caps} target caps stated");

        foreach (var unread in resolver.Falloffs.Unread.Distinct(StringComparer.Ordinal))
        {
            Console.WriteLine($"    {unread}");
        }

        Console.WriteLine(
            $"  {resolver.Deltas.Read} of {resolver.Deltas.Calls} {StaggerDeltas.Execution} magnitudes read as an expression");

        foreach (var unread in resolver.Deltas.Unread.Distinct(StringComparer.Ordinal))
        {
            Console.WriteLine($"    {unread}");
        }

        Console.WriteLine(
            $"  {resolver.Rolls.Calls - resolver.Rolls.Unread.Count} of {resolver.Rolls.Calls} proc-per-minute rolls " +
            "read a rate as a row and attributes");

        Console.WriteLine($"  {resolver.Commits.Waits} commit waits read");

        Console.WriteLine(
            $"  {resolver.EndPaths.Abilities} creature abilities with a route to K2_EndAbility, " +
            $"{resolver.EndPaths.Waits - resolver.EndPaths.Unread} of {resolver.EndPaths.Waits} waits with their seconds read");

        foreach (var truncated in resolver.EndPaths.Truncated)
        {
            Console.WriteLine($"    {truncated} has more than {EndAbilityPaths.MaxPaths} routes to K2_EndAbility");
        }

        foreach (var unread in resolver.Commits.Unread.Distinct(StringComparer.Ordinal))
        {
            Console.WriteLine($"  commit wait unread: {unread}");
        }

        foreach (var unread in resolver.Rolls.Unread.Distinct(StringComparer.Ordinal))
        {
            Console.WriteLine($"    {unread}");
        }
        Console.WriteLine(
            $"  {resolver.SpreadOverrides} coefficient rows banded by the Spread row their effect overrides " +
            $"with, {resolver.SpreadPresetDefaults} by an effect's calculation preset");

        foreach (var row in resolver.SpreadRowsUnbindable)
        {
            Console.WriteLine($"  {row} is overridden onto an effect but no constants table declares it");
        }

        foreach (var row in resolver.SpreadContested)
        {
            Console.WriteLine($"  no band for {row}: two effects bind it under different presets");
        }
        Console.WriteLine("wrote the settings the documents are read against");

        return ProjectSettings.Version(provider);
    }

    private static string Literal(IReadOnlyDictionary<string, int> counts) =>
        counts.Count == 0
            ? "none"
            : string.Join(
                ", ",
                counts.OrderByDescending(entry => entry.Value)
                    .ThenBy(entry => entry.Key, StringComparer.Ordinal)
                    .Select(entry => $"{entry.Key} x{entry.Value}"));
}
