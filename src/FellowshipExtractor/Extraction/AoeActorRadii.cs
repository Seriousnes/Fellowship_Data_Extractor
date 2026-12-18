using CUE4Parse.FileProvider;
using CUE4Parse.MappingsProvider;
using CUE4Parse.UE4.Assets.Exports;
using CUE4Parse.UE4.Kismet;
using CUE4Parse.UE4.Objects.UObject;

using Fellowship.SDK.Models;

namespace FellowshipExtractor.Extraction;

/// <summary>
/// The radius of each effect an ability graph spawns a <c>CRAoeActorBase</c> with. The graph sets the actor's
/// <c>GameplayEffectSpecHandle</c> to the effect's spec and its <c>AoeRadius</c> to a number. The actor applies the
/// effect to each character inside that sphere and removes it outside, so the number is the effect's radius.
/// <c>GA_Warmaster_AoeIncite</c> sets the spec of <c>GE_Warmaster_AoeIncite_FriendlyAura_Buff</c> and
/// <c>Warmaster.AoeIncite.AoeRadius</c> on <c>BP_Warmaster_AoeIncite_Aura_AoeActor</c>.
/// </summary>
public sealed class AoeActorRadii
{
    private const string AoeActorClass = "CRAoeActorBase";
    private const string SpecProperty = "GameplayEffectSpecHandle";
    private const string RadiusProperty = "AoeRadius";
    private const string PropertySetter = "PropertyByName";
    private const string Spawning = "Spawn";
    private const string ClassSuffix = "_C";
    private const int MaxDepth = 16;

    private readonly AbstractFileProvider _provider;
    private readonly TypeMappings _mappings;
    private readonly ConstantsTable _constants;
    private readonly Dictionary<string, bool> _aoeClasses = new(StringComparer.OrdinalIgnoreCase);
    private readonly Lazy<Dictionary<string, List<ActorSpec>>> _byEffect;
    private readonly List<string> _unread = [];

    /// <summary>Each effect spec an ability graph sets on an AoE actor with no <c>AoeRadius</c> the reader reads.</summary>
    public IReadOnlyList<string> Unread
    {
        get
        {
            _ = _byEffect.Value;
            return _unread;
        }
    }

    /// <summary>One effect spec an ability graph sets on one actor, with the radius the graph sets on that actor.</summary>
    public sealed record ActorSpec(string Ability, string Actor, double Radius, FieldSource? Source);

    public AoeActorRadii(
        AbstractFileProvider provider,
        TypeMappings mappings,
        ConstantsTable constants,
        IEnumerable<string> abilities,
        Func<string, UObject?> load)
    {
        _provider = provider;
        _mappings = mappings;
        _constants = constants;

        var named = abilities.ToArray();
        _byEffect = new(() => Index(named, load));
    }

    /// <summary>Every AoE actor each ability graph sets the effect's spec on.</summary>
    public IReadOnlyList<ActorSpec> Of(string effect) =>
        _byEffect.Value.TryGetValue(effect, out var specs) ? specs : [];

    /// <summary>The radius every AoE actor with the effect's spec agrees on, with its source.</summary>
    public (double Radius, FieldSource? Source)? Radius(string effect)
    {
        if (Of(effect) is not [var first, ..] specs) return null;
        if (specs.Any(other => other.Radius != first.Radius)) return null;

        var sources = specs
            .Select(other => other.Source)
            .DistinctBy(source => source is null ? null : $"{source.Kind}|{string.Join(",", source.Rows)}")
            .ToArray();

        return (first.Radius, sources is [var only] ? only : null);
    }

    private Dictionary<string, List<ActorSpec>> Index(IReadOnlyList<string> abilities, Func<string, UObject?> load)
    {
        var byEffect = new Dictionary<string, List<ActorSpec>>(StringComparer.OrdinalIgnoreCase);

        foreach (var ability in abilities)
        {
            if (load(ability) is not { } cdo) continue;

            foreach (var (effect, actor, radius, source) in Read(cdo))
            {
                if (!byEffect.TryGetValue(effect, out var specs)) byEffect[effect] = specs = [];
                specs.Add(new ActorSpec(ability, actor, radius, source));
            }
        }

        return byEffect;
    }

    private IEnumerable<(string Effect, string Actor, double Radius, FieldSource? Source)> Read(UObject cdo)
    {
        foreach (var export in cdo.Owner?.GetExports() ?? [])
        {
            if (export is not UStruct { ScriptBytecode: { Length: > 0 } bytecode } body) continue;

            var actors = new Dictionary<string, string>(StringComparer.Ordinal);
            var locals = new Dictionary<string, List<KismetExpression>>(StringComparer.Ordinal);

            foreach (var statement in bytecode)
            {
                if (Assigned(statement) is var (variable, value) && DynamicTextFloats.Name(variable) is { } local)
                {
                    if (!locals.TryGetValue(local, out var held)) locals[local] = held = [];
                    held.Add(value);
                }

                Spawned(statement, actors);
            }

            if (actors.Count == 0) continue;

            var walk = new BareStateWalk(body, cdo, _constants, _mappings);
            var specs = new Dictionary<string, string>(StringComparer.Ordinal);
            var radii = new Dictionary<string, (double Radius, FieldSource? Source)>(StringComparer.Ordinal);

            foreach (var statement in bytecode)
            {
                if (Set(statement) is var (actor, property, value) && actors.ContainsKey(actor))
                {
                    if (property.Equals(SpecProperty, StringComparison.Ordinal) &&
                        SetByCallerDurations.Spec(value, locals, cdo, 0, []) is { } effect)
                    {
                        specs[actor] = effect;
                    }
                    else if (property.Equals(RadiusProperty, StringComparison.Ordinal) &&
                             walk.Traced(value) is ({ } radius, var source))
                    {
                        radii[actor] = (radius, source);
                    }
                }

                walk.Bind(statement);
            }

            foreach (var (actor, effect) in specs)
            {
                if (!IsAoeActor(actors[actor])) continue;

                if (!radii.TryGetValue(actor, out var radius))
                {
                    _unread.Add($"{cdo.Owner?.Name} sets the spec of {effect} on {RowSinks.Leaf(actors[actor])} with no AoeRadius read");
                    continue;
                }

                yield return (effect, RowSinks.Leaf(actors[actor]), radius.Radius, radius.Source);
            }
        }
    }

    /// <summary>
    /// Each local a spawning call writes the spawned actor to, with the actor's class: the call's out parameter, or
    /// the local the call's return value is assigned to.
    /// </summary>
    private static void Spawned(KismetExpression statement, Dictionary<string, string> actors)
    {
        var assigned = Assigned(statement) is var (variable, value) ? (Local: DynamicTextFloats.Name(variable), Value: value) : default;
        var call = RowSinks.Invoking(assigned.Value ?? statement);

        if (call is null || RowSinks.Calling(call) is not { } called || !called.Contains(Spawning, StringComparison.Ordinal)) return;

        var parameters = RowSinks.Parameters(call);

        if (parameters
                .OfType<EX_ObjectConst>()
                .Select(constant => PropertyWalk.AsString(constant.Value))
                .FirstOrDefault(path => path?.EndsWith(ClassSuffix, StringComparison.Ordinal) == true) is not { } path)
        {
            return;
        }

        if (assigned.Local is { } returned) actors[returned] = path;

        if (parameters is [.., EX_LocalOutVariable or EX_LocalVariable] && DynamicTextFloats.Name(parameters[^1]) is { } written)
        {
            actors[written] = path;
        }
    }

    /// <summary>
    /// The actor local, property name and value of a statement setting a property of a spawned actor: a call to
    /// <c>Set…PropertyByName</c>, or an assignment through the actor's context.
    /// </summary>
    private static (string Actor, string Property, KismetExpression Value)? Set(KismetExpression statement)
    {
        if (RowSinks.Invoking(statement) is { } call && RowSinks.Calling(call) is { } called &&
            called.Contains(PropertySetter, StringComparison.Ordinal) &&
            RowSinks.Parameters(call) is [var target, EX_NameConst named, var value, ..] &&
            DynamicTextFloats.Name(target) is { } actor)
        {
            return (actor, named.Value.Text, value);
        }

        if (Assigned(statement) is var (variable, assigned) &&
            variable is EX_Context { ObjectExpression: { } owner, ContextExpression: { } member } &&
            DynamicTextFloats.Name(owner) is { } holder && DynamicTextFloats.Name(member) is { } property)
        {
            return (holder, property, assigned);
        }

        return null;
    }

    private bool IsAoeActor(string classPath)
    {
        if (_aoeClasses.TryGetValue(classPath, out var known)) return known;

        var native = ClassDefaults.Load(classPath, _provider) is { } actor ? ClassDefaults.NativeParent(actor, _provider) : null;
        var name = native?[(native.LastIndexOf('.') + 1)..];
        var found = false;

        for (var depth = 0; name is not null && depth < MaxDepth; depth++)
        {
            if (name == AoeActorClass)
            {
                found = true;
                break;
            }

            name = _mappings.Types.TryGetValue(name, out var type) ? type.SuperType : null;
        }

        return _aoeClasses[classPath] = found;
    }

    private static (KismetExpression Variable, KismetExpression Value)? Assigned(KismetExpression statement) =>
        statement switch
        {
            EX_Let let when let.Variable is not null && let.Assignment is not null => (let.Variable, let.Assignment),
            EX_LetObj let when let.Variable is not null && let.Assignment is not null => (let.Variable, let.Assignment),
            EX_LetBool let when let.Variable is not null && let.Assignment is not null => (let.Variable, let.Assignment),
            _ => null,
        };
}
