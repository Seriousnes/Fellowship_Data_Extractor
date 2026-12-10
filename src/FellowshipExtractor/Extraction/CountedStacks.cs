namespace FellowshipExtractor.Extraction;

/// <summary>
/// Gives an effect with a description value for one stack of another effect that effect's stack count cap. Everlasting
/// Spirit's 0.5% is for one stack of <c>GE_Meiko_InstantSelfDefensive_HealBonusTracker</c>, capped at 50.
/// </summary>
public static class CountedStacks
{
    public static IReadOnlyList<Entity> Mark(IReadOnlyList<Entity> entities)
    {
        var capped = entities.Where(entity => entity is { Type: EntityType.Effect, MaxStacks: not null }).ToArray();

        return
        [
            .. entities.Select(entity => Counted(entity, capped) is { } counted
                ? entity with
                {
                    CountedMaxStacks = counted.MaxStacks,
                    FieldSources = FieldSources.Set(
                        entity.FieldSources,
                        nameof(Entity.CountedMaxStacks),
                        FieldSources.Get(counted.FieldSources, nameof(Entity.MaxStacks))),
                }
                : entity),
        ];
    }

    private static Entity? Counted(Entity entity, IReadOnlyList<Entity> capped)
    {
        if (entity.Type != EntityType.Effect) return null;

        var found = (entity.Placeholders?.Values ?? [])
            .Select(placeholder => placeholder.CountedStack)
            .OfType<CountedStack>()
            .Distinct()
            .SelectMany(stack => capped.Where(effect => Holds(effect, stack)))
            .DistinctBy(effect => effect.MaxStacks)
            .ToArray();

        return found is [var only] ? only : null;
    }

    private static bool Holds(Entity effect, CountedStack stack) =>
        (stack.AssetTag is { } tag && effect.EffectAssetTags?.Contains(tag, StringComparer.Ordinal) is true) ||
        (stack.GrantedAbility is { } ability &&
         effect.GrantedAbilityNames?.Contains(ability, StringComparer.OrdinalIgnoreCase) is true);
}
