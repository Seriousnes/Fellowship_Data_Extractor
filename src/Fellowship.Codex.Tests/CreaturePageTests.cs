using System.Net;
using System.Text.RegularExpressions;

using Microsoft.Extensions.DependencyInjection;

namespace Fellowship.Codex.Tests;

[Collection(Admin.Name)]
public sealed class CreaturePageTests(AdminHost host)
{
    private IEntityStoreService Store => host.Factory.Services.GetRequiredService<IEntityStoreService>();

    private ICodexViewService Ui => host.Factory.Services.GetRequiredService<ICodexViewService>();

    private async Task<string> Page(CreatureDocument creature)
    {
        var cancellation = TestContext.Current.CancellationToken;

        var response = await host.Client().GetAsync(Ui.Path(creature), cancellation);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        return WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync(cancellation));
    }

    private static int Chips(string body, string text) =>
        Regex.Matches(body, $@"<span class=""cx-chip""[^>]*>{Regex.Escape(text)}</span>").Count;

    [Fact]
    public async Task An_ability_slot_has_a_chip_for_its_required_pinnacle_tier()
    {
        var creatures = Store.Entities.OfType<CreatureDocument>()
            .Where(creature => creature.Abilities?.Any(slot => slot.RequiredPinnacleTier is not null) is true)
            .ToArray();

        Assert.NotEmpty(creatures);

        foreach (var creature in creatures)
        {
            var body = await Page(creature);

            Assert.All(
                creature.Abilities!
                    .Where(slot => slot.RequiredPinnacleTier is not null)
                    .GroupBy(slot => slot.RequiredPinnacleTier!, StringComparer.Ordinal),
                tier => Assert.Equal(tier.Count(), Chips(body, $"Pinnacle {tier.Key}")));
        }
    }

    [Fact]
    public async Task An_ability_slot_with_no_required_pinnacle_tier_has_no_such_chip()
    {
        var creature = Store.Entities.OfType<CreatureDocument>().First(row =>
            row.Abilities is { Count: > 0 } slots && slots.All(slot => slot.RequiredPinnacleTier is null));

        Assert.DoesNotMatch(@"<span class=""cx-chip""[^>]*>Pinnacle ", await Page(creature));
    }
}
