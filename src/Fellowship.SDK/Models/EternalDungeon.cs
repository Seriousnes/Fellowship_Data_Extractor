namespace Fellowship.SDK.Models;

public sealed record EternalDungeon(string Key, int Difficulty)
{
    public IReadOnlyList<EntityReference>? ActiveModifiers { get; init; }
}

public sealed record LeagueDifficulties(string LeagueID, IReadOnlyList<int> Difficulties);
