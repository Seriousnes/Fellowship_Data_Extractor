using System.Globalization;

using CUE4Parse.FileProvider;

namespace FellowshipExtractor.Extraction;

/// <summary>
/// A hero's Mana regeneration, as the shipping binary runs it (build 26320967): a one-shot timer of each character
/// (handle at character +0xA78, start 0x145316A30) set again in its own callback 0x1453096E0, on the timer manager whose
/// tick (0x144057ED0) fires a timer once a frame at most, on the first frame its expiry is passed. The server's frame
/// rate is the net driver's <c>NetServerMaxTickRate</c>.
/// </summary>
public static class ManaRegenerations
{
    public const string GameEngineConfig = "fellowship/Config/DefaultEngine.ini";
    public const string BaseEngineConfig = "Engine/Config/BaseEngine.ini";
    public const string NetDriverSection = "/Script/OnlineSubsystemUtils.IpNetDriver";

    private const string TickRateKey = "NetServerMaxTickRate";

    public static ManaRegeneration Read(AbstractFileProvider provider)
    {
        var rate = TickRate(provider, GameEngineConfig) ?? TickRate(provider, BaseEngineConfig)
            ?? throw new InvalidOperationException(
                $"Neither {GameEngineConfig} nor {BaseEngineConfig} sets {TickRateKey} in [{NetDriverSection}].");

        return new ManaRegeneration
        {
            DisplayText =
                "Each tick sets Mana to min(Mana + MaxMana × R, MaxMana) while the hero is alive and below MaxMana, " +
                "then starts the next tick T seconds later. The tick fires on the first server frame past its " +
                "expiry and keeps no remainder, so ticks are ceil(T × F) frames apart. In combat (the hero has the " +
                "in-combat tag) T is ManaRegenTickTime and R ManaRegenRate; out of combat they are " +
                "OutOfCombatManaRegenTickTime and OutOfCombatManaRegenRate.",
            Symbols =
            [
                new("T", "the tick time in seconds"),
                new("R", "the share of MaxMana a tick gives"),
                new("F", "the server's frame rate, serverTickRate"),
            ],
            InCombatTag = "CharacterContext.InCombat",
            TickTimeAttribute = "ManaRegenTickTime",
            RateAttribute = "ManaRegenRate",
            OutOfCombatTickTimeAttribute = "OutOfCombatManaRegenTickTime",
            OutOfCombatRateAttribute = "OutOfCombatManaRegenRate",
            ServerTickRate = rate,
        };
    }

    private static double? TickRate(AbstractFileProvider provider, string path)
    {
        if (!provider.Files.ContainsKey(path)) return null;

        ConfigIni config;

        try
        {
            config = ConfigIni.Read(provider, path, NetDriverSection);
        }
        catch (InvalidOperationException)
        {
            return null;
        }

        if (!config.Keys.Contains(TickRateKey, StringComparer.OrdinalIgnoreCase)) return null;

        return double.TryParse(config.Text(TickRateKey), NumberStyles.Float, CultureInfo.InvariantCulture, out var rate)
            ? rate
            : throw new InvalidOperationException(
                $"[{NetDriverSection}] in {path} sets {TickRateKey} to '{config.Text(TickRateKey)}', not a number.");
    }
}
