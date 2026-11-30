namespace FellowshipExtractor.Tests;

public sealed class EffectDurationRefreshTests
{
    [Fact]
    public void TheSettingsStateTheCarryOverOfARefreshedEffect()
    {
        var refresh = Export.Loaded.Settings.EffectDurationRefresh;

        Assert.Equal("EffectLogic.CarryOverDuration", refresh.CarryOverTag);
        Assert.Equal("EffectLogic.Proc", refresh.ExcludedTag);
        Assert.Equal(0.3, refresh.CarryOverLimit, 6);
        Assert.Contains("D + clamp(D × L, 0, R)", refresh.DisplayText);
    }
}
