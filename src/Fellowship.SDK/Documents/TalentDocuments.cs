using Fellowship.SDK.Models;

namespace Fellowship.SDK.Documents;

public sealed class TalentDocument : EntityDocument
{
    /// <summary>
    /// The number of the talent's <c>Talent.ID.Talent&lt;N&gt;</c> slot in its hero's tree, and the id of its
    /// <see cref="TalentSlotDocument"/>. A combat log lists talents by the text order of the slot tag: 1, 10, 11, 2.
    /// </summary>
    public int? Slot { get; init; }

    public string? Description { get; init; }
    public string? Icon { get; init; }
    public IReadOnlyList<Placeholder>? Placeholders { get; init; }
    public IReadOnlyList<string>? ScalesOff { get; init; }

    /// <summary>Proc-per-minute rolls the granted abilities make, each with the rate it is made at.</summary>
    public IReadOnlyList<ProcRoll>? ProcRolls { get; init; }

    public double? Cooldown { get; init; }
    public double? Duration { get; init; }
    public double? Range { get; init; }
    public double? Radius { get; init; }
    public double? Cost { get; init; }

    public IReadOnlyList<TargetCountFalloff>? TargetCountFalloff { get; init; }

    public IReadOnlyList<EntityReference>? Grants { get; init; }

    /// <summary>Effects the abilities it grants apply or have as parts.</summary>
    public IReadOnlyList<EntityReference>? Applies { get; init; }

    public IReadOnlyList<ResourceGain>? Generates { get; init; }

    public IReadOnlyList<Change>? Changes { get; init; }

    public IReadOnlyDictionary<string, double>? Constants { get; init; }

    public IReadOnlyList<EntityReference>? Origins { get; init; }
}
