using Microsoft.Extensions.Primitives;

using Fellowship.SDK.Documents;

using Fellowship.Codex.Models;
using Fellowship.Codex.Services;

namespace Fellowship.Codex.Endpoints;

/// <summary>The entity version an entity page address names, live or removed from the build.</summary>
/// <param name="Hero">The query's hero as written, which may name no hero.</param>
/// <param name="Removal">Set when the newest build has no such entity.</param>
public sealed record PageAddress(EntityType Type, EntityDocument Document, string? Hero, Removal? Removal)
{
    public static PageAddress? Find(
        string slug,
        int id,
        string? named,
        Dictionary<string, StringValues> query,
        IEntityStoreService store,
        IExportHistoryService history)
    {
        if (!EntityTypes.TryParse(slug, out var type) || !PublicTypes.IsListed(type)) return null;

        var live = store.All(type, id);
        var removal = live.Count > 0 ? null : history.Removed(type, id);

        if ((removal?.Readings ?? live) is not { Count: > 0 } readings) return null;

        var hero = query.TryGetValue(QueryKeys.Key(ReadingParameter.Hero), out var given)
            ? StatQuery.NullIfEmpty(given.FirstOrDefault())
            : null;
        var wearer = store.Hero(hero);

        var document = (wearer is null ? null : readings.FirstOrDefault(reading => EntityStore.Reads(reading, wearer)))
            ?? readings.FirstOrDefault(reading => PublicTypes.Segment(reading) == named)
            ?? readings[0];

        return new PageAddress(type, document, hero, removal);
    }
}
