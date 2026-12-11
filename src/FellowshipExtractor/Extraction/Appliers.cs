using Fellowship.SDK.Documents;
using Fellowship.SDK.Models;

namespace FellowshipExtractor.Extraction;

/// <summary>
/// The record whose <c>applies</c> has an effect, for each effect with one. A record of another type applies the effect
/// through an ability, so an ability or effect comes before it. An effect with several is left out.
/// </summary>
public static class Appliers
{
    public static IReadOnlyDictionary<int, (EntityType Type, int Id)> Of(IReadOnlyList<EntityDocument> documents)
    {
        var appliers = new Dictionary<int, List<(EntityType Type, int Id)>>();

        foreach (var document in documents)
        {
            (EntityType Type, int Id) applier = (EntityTypes.TypeOf(document), document.Id);

            foreach (var effect in Applies(document))
            {
                if (effect.Type != EntityType.Effect || (effect.Type, effect.Id) == applier) continue;
                if (!appliers.TryGetValue(effect.Id, out var held)) appliers[effect.Id] = held = [];
                if (!held.Contains(applier)) held.Add(applier);
            }
        }

        var sole = new Dictionary<int, (EntityType Type, int Id)>();

        foreach (var (effect, held) in appliers)
        {
            var own = held.Where(applier => applier.Type is EntityType.Ability or EntityType.Effect).ToArray();

            if (own is [var one]) sole[effect] = one;
            else if (own.Length == 0 && held is [var other]) sole[effect] = other;
        }

        return sole;
    }

    private static IReadOnlyList<EntityReference> Applies(EntityDocument document) =>
        document.GetType().GetProperty(nameof(EffectDocument.Applies))?.GetValue(document) as IReadOnlyList<EntityReference>
        ?? [];
}
