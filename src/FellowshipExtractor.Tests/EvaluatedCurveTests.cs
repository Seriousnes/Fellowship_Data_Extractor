using System.Text.Json.Nodes;

namespace FellowshipExtractor.Tests;

public sealed class EvaluatedCurveTests
{
    private const int CalamityRift = 758;

    private static JsonObject Body(EntityType type, int id) =>
        Export.Loaded.Documents
            .Where(document => document.Type == type && document.Id == id)
            .Select(document => document.Body)
            .FirstOrDefault()
        ?? throw new InvalidOperationException($"{type} {id} is not in the export. Either the id moved or the entity is gone.");

    [Fact]
    public void Calamity_Rift_reads_its_distance_damage_curve_in_steps()
    {
        var curve = Assert.Single(Body(EntityType.Ability, CalamityRift)["curves"]?.AsArray() ?? [])!.AsObject();

        Assert.Equal("DamageCurve", (string?)curve["property"]);
        Assert.Equal("RCIM_Constant", (string?)curve["curve"]!["interpolation"]);

        var points = curve["curve"]!["points"]!.AsArray()
            .Select(point => ((double)point!["time"]!, (double)point["value"]!))
            .ToArray();

        Assert.Equal([(-1000.0, 1.0), (0.0, 0.6), (500.0, 0.3), (1000.0, 0.1)], points.Select(p => (p.Item1, Math.Round(p.Item2, 6))));
    }
}
