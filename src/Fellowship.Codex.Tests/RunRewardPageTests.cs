using System.Net;
using System.Text.RegularExpressions;

using Microsoft.Extensions.DependencyInjection;

using Fellowship.SDK.Models;

namespace Fellowship.Codex.Tests;

[Collection(Admin.Name)]
public sealed partial class RunRewardPageTests(AdminHost host)
{
    private IEntityStoreService Store => host.Factory.Services.GetRequiredService<IEntityStoreService>();

    private RunRewardEntry Entry(LeagueKind kind) => Store.Settings.RunRewards.Single(entry => entry.Kind == kind);

    private IReadOnlyList<string> LevelTypes(LeagueKind kind) =>
        RunRewardTables.LevelTypes(Entry(kind), Store.Entities.OfType<DungeonDocument>());

    private IReadOnlyList<RunRewardRow> Rows(LeagueKind kind) =>
        RunRewardTables.Rows(Entry(kind), LevelTypes(kind), RunRewardTables.Rarities(Entry(kind), Store.Settings));

    [Fact]
    public void Consecutive_difficulties_with_equal_rewards_share_a_row()
    {
        Assert.Equal(
            [(1, 1), (2, 2), (3, 3), (4, 4), (5, 5), (6, 6), (7, 20), (21, 29), (30, 39), (40, 49), (50, 50)],
            Rows(LeagueKind.Eternal).Select(row => (row.From, row.To)));
        Assert.Equal([14, 19, 27], Rows(LeagueKind.Pinnacle).Select(row => row.From));
    }

    [Fact]
    public void The_rows_cover_every_difficulty_of_the_table_once()
    {
        foreach (var kind in new[] { LeagueKind.Eternal, LeagueKind.Pinnacle })
        {
            var listed = Entry(kind).Leagues.SelectMany(league => league.Difficulties).ToArray();

            Assert.All(listed, difficulty =>
                Assert.Single(Rows(kind), row => row.From <= difficulty && difficulty <= row.To));
        }
    }

    [Theory]
    [InlineData("Dungeon", 1, 2, 2)]
    [InlineData("Dungeon", 50, 6, 2)]
    [InlineData("Adventure", 20, 1, 1)]
    [InlineData("Adventure", 21, 2, 1)]
    public void Extra_gear_rolls_add_low_rolls_to_the_base(string levelType, int difficulty, int low, int high) =>
        Assert.Equal(
            new RunRewardGearRolls(low, high),
            RunRewardTables.GearRolls(Entry(LeagueKind.Eternal), levelType, difficulty));

    [Fact]
    public void A_table_has_the_level_types_of_the_dungeons_in_its_leagues()
    {
        Assert.Equal(["Dungeon", "Adventure"], LevelTypes(LeagueKind.Eternal));
        Assert.Equal(["Dungeon"], LevelTypes(LeagueKind.Pinnacle));
    }

    [Fact]
    public void The_legendary_item_level_is_absent_where_its_weight_is_zero()
    {
        var rows = Rows(LeagueKind.Eternal);

        Assert.All(rows.Where(row => row.To < 7), row => Assert.Null(row.Legendary));
        Assert.All(rows.Where(row => row.From >= 7), row => Assert.Equal(360, row.Legendary));
    }

    [Fact]
    public void A_start_level_has_the_first_eternal_difficulty_whose_high_item_level_reaches_it()
    {
        var levels = RunRewardTables.StartLevels(Store.Settings.Items, Entry(LeagueKind.Eternal))
            .ToDictionary(level => level.Slot, level => level.Difficulty);

        Assert.Equal(1, levels["Neck"]);
        Assert.Equal(2, levels["Relic"]);
        Assert.Equal(3, levels["Weapon"]);
        Assert.Equal(4, levels["Charm"]);
    }

    [Fact]
    public async Task The_page_prints_each_table()
    {
        var body = WebUtility.HtmlDecode(
            await host.Client().GetStringAsync(ToolPages.RunRewards, TestContext.Current.CancellationToken));

        var rows = Row().Matches(body)
            .Select(row => string.Join('|', Cell().Matches(row.Value).Select(cell => cell.Groups[1].Value.Trim())))
            .ToArray();

        Assert.Contains("7–20|315|315|360|2 Low + 2 High|1 Low + 1 High||||97|3", rows);
        Assert.Contains("6|285|300||2 Low + 2 High|1 Low + 1 High|||25|50|", rows);
        Assert.Contains("19|315|315|360|4 Low + 2 High|92.25|7.5", rows);
        Assert.Contains("Hardcore|+45|+45|315|1 Low + 1 High", rows);
        Assert.Contains("Charm|180|4", rows);
        Assert.Contains(">Regal</th>", body);
        Assert.DoesNotContain(">Common</th>", body);
    }

    [GeneratedRegex("<tr[^>]*>.*?</tr>", RegexOptions.Singleline)]
    private static partial Regex Row();

    [GeneratedRegex("<t[hd][^>]*>(.*?)</t[hd]>", RegexOptions.Singleline)]
    private static partial Regex Cell();
}
