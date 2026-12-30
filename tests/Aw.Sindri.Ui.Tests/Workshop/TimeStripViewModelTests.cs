using Aw.Kernel.Testing;
using Aw.Sindri.Ui.ViewModels.Workshop;

namespace Aw.Sindri.Ui.Tests.Workshop;

/// <summary>Time Strip view model: expansion, D5 refusal banner, barrier release, proportional bar widths, and Uncovered count.</summary>
[Lane(TestLane.Unit)]
public sealed class TimeStripViewModelTests
{
    [Fact]
    public void Starts_collapsed_on_foreign_tier_and_auto_expands_on_d5_trust_refusal()
    {
        var vm = new TimeStripViewModel();

        Assert.False(vm.IsExpanded);
        Assert.Equal(TimeStripTrustLevel.Foreign, vm.TrustLevel);

        var added = vm.AddRule(new TimeStripRuleRow("r1", "POST", "/api/orders", TimeStripActionKind.Duplicate));

        Assert.False(added);
        Assert.Empty(vm.Rules);
        Assert.True(vm.HasRefusal);
        Assert.True(vm.IsExpanded);
    }

    [Fact]
    public void Preview_refuses_write_or_duplicate_rules_while_owned_permits_them()
    {
        var vm = new TimeStripViewModel();
        vm.SetTrustLevel(TimeStripTrustLevel.Preview);

        Assert.False(vm.AddRule(new TimeStripRuleRow("r-write", "POST", "/api/orders", TimeStripActionKind.Delay, DelayMs: 100)));
        Assert.True(vm.AddRule(new TimeStripRuleRow("r-read", "GET", "/api/items", TimeStripActionKind.Delay, DelayMs: 100)));

        vm.SetTrustLevel(TimeStripTrustLevel.Owned);
        Assert.True(vm.AddRule(new TimeStripRuleRow("r-dup", "POST", "/api/orders", TimeStripActionKind.Duplicate)));
        Assert.Equal(2, vm.Rules.Count);
        Assert.False(vm.HasRefusal);
    }

    [Fact]
    public void Tracks_uncovered_flows_barrier_release_and_proportional_bar_widths()
    {
        string? released = null;
        var vm = new TimeStripViewModel(id => released = id);
        vm.SetTrustLevel(TimeStripTrustLevel.Owned);
        vm.SetHeldCount(2);

        vm.RecordFlow(new TimeStripFlowRow("f1", "GET", "/api/items", 40.0, IsUncovered: false, "200"));
        vm.RecordFlow(new TimeStripFlowRow("f2", "POST", "https://external.example.test/beacon", 200.0, IsUncovered: true, "Uncovered"));

        Assert.Equal(1, vm.UncoveredCount);
        Assert.True(vm.HasUncovered);
        Assert.True(TimeStripViewModel.ProportionalBarWidth(200.0, 200.0) > TimeStripViewModel.ProportionalBarWidth(40.0, 200.0));

        vm.ReleaseBarrier("checkout-b1");
        Assert.Equal("checkout-b1", released);
        Assert.Equal(0, vm.HeldCount);
    }
}
