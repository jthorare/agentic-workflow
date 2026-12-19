using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Billing;

namespace Aw.Sindri.Tests.Billing;

/// <summary>The stage choice: included allotment first, extra usage strictly last, and an unreadable reader never opens the paid stage.</summary>
[Lane(TestLane.Unit)]
public sealed class QuotaStagesTests
{
    [Fact]
    public void Below_the_soft_cap_the_primary_allotment_is_used()
        => Assert.Equal(QuotaStage.IncludedPrimary, QuotaStages.Choose(0.79, cheaperTierAvailable: true, secondary: null).Value);

    [Fact]
    public void At_the_soft_cap_a_cheaper_tier_comes_before_anything_paid()
        => Assert.Equal(QuotaStage.CheaperOrSecondary, QuotaStages.Choose(0.80, cheaperTierAvailable: true, secondary: null).Value);

    [Fact]
    public void With_no_cheaper_tier_a_secondary_with_room_comes_next()
        => Assert.Equal(QuotaStage.CheaperOrSecondary, QuotaStages.Choose(0.95, cheaperTierAvailable: false, secondary: (0.30, true)).Value);

    [Theory]
    [InlineData(0.95, false)]
    [InlineData(0.95, true)]
    public void Extra_usage_is_last(double secondaryUsed, bool hasSecondary)
        => Assert.Equal(QuotaStage.ExtraUsage, QuotaStages.Choose(1.2, cheaperTierAvailable: false, secondary: hasSecondary ? (secondaryUsed, true) : null).Value);

    [Fact]
    public void An_unreadable_primary_is_an_error_never_a_reason_to_pay()
        => Assert.Equal(SindriErrors.QuotaUnknown.Code, QuotaStages.Choose(primaryUsed: null, cheaperTierAvailable: false, secondary: null).Error.Code);

    [Fact]
    public void An_unreadable_secondary_is_an_error_when_the_choice_needs_it()
    {
        Assert.Equal(SindriErrors.QuotaUnknown.Code, QuotaStages.Choose(0.99, cheaperTierAvailable: false, secondary: (null, true)).Error.Code);
        Assert.Equal(QuotaStage.IncludedPrimary, QuotaStages.Choose(0.10, cheaperTierAvailable: false, secondary: (null, true)).Value);
    }

    [Fact]
    public void A_reading_that_is_not_a_number_is_unknown_not_below_the_soft_cap()
        => Assert.Equal(SindriErrors.QuotaUnknown.Code, QuotaStages.Choose(double.NaN, cheaperTierAvailable: true, secondary: null).Error.Code);

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(0.0)]
    [InlineData(1.5)]
    public void A_soft_cap_that_is_not_a_fraction_falls_back_to_the_default(double softCap)
    {
        var chosen = QuotaStages.Choose(primaryUsed: 0.5, cheaperTierAvailable: false, secondary: null, softCap);

        Assert.Equal(QuotaStage.IncludedPrimary, chosen.Value);
    }
}
