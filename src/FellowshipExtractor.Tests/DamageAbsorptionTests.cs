namespace FellowshipExtractor.Tests;

public sealed class DamageAbsorptionTests
{
    [Fact]
    public void TheSettingsStateTheSplitOfAHitOverTheAbsorptionEffects()
    {
        var absorption = Export.Loaded.Settings.DamageAbsorption;

        Assert.Equal("EffectType.Absorption", absorption.EffectTag);
        Assert.Equal("SetByCaller.System.EffectAbsorptionPool", absorption.PoolMagnitude);
        Assert.Equal("SetByCaller.System.EffectAbsorptionConsumptionScaler", absorption.ConsumptionScalerMagnitude);
        Assert.Equal(1, absorption.DefaultConsumptionScaler);
        Assert.Equal(0.5, absorption.DeductionCritScaler);
        Assert.Equal("CritChance", absorption.CritChanceAttribute);
        Assert.Equal(30, absorption.MostPasses);
        Assert.Contains("2c ÷ (1 + c)", absorption.DisplayText);
        Assert.Contains("after mitigation and DamageMitigationScale", absorption.DisplayText);
        Assert.Contains("rest of the hit ÷ DamageMitigationScale goes through mitigation", absorption.DisplayText);
        Assert.Equal("D × max(DamageMitigationScale, 0)", absorption.Symbols.Single(symbol => symbol.Symbol == "S").Meaning);
        Assert.Contains("absorption left", absorption.LoggedAmountText);
    }

    [Fact]
    public void EachSymbolNamesOneQuantity()
    {
        var absorption = Export.Loaded.Settings.DamageAbsorption;

        Assert.DoesNotContain(absorption.Symbols.GroupBy(symbol => symbol.Symbol), symbols => symbols.Count() > 1);
        Assert.Contains("AbsorbScaler", absorption.Symbols.Single(symbol => symbol.Symbol == "R").Meaning);
    }
}
