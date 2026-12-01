namespace FellowshipExtractor.Tests;

public sealed class SpiritPointTests
{
    [Fact]
    public void TheSettingsStateTheSpiritGrantForDamageAndTheProcChance()
    {
        var spirit = Export.Loaded.Settings.SpiritPoints;

        Assert.NotNull(spirit);
        Assert.Equal("GA_Shared_Passive_SpiritMechanic", spirit.GrantAbility);
        Assert.Equal(0.25, spirit.DamageScaler, 6);
        Assert.Equal("Hero.SpiritPointGain.SpiritPointsFromDamageScaler", spirit.DamageScalerRow);
        Assert.Equal(4, spirit.TimerExpiredMultiplier, 6);
        Assert.Equal("Hero.SpiritPointGain.DungeonTimerExpiredMultiplier", spirit.TimerExpiredMultiplierRow);
        Assert.Equal("GE_Shared_SpiritPointGain", spirit.GainEffect);
        Assert.Equal("SetByCaller.SpiritPoints", spirit.SetByCallerTag);
        Assert.Contains("x / (x + 1)", spirit.RefundChanceText);
    }
}
