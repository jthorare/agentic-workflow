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
        Assert.False(vm.AddRule(new TimeStripRuleRow("r-wss", "WSS", "/ws/orders", TimeStripActionKind.Drop)));
        Assert.False(vm.AddRule(new TimeStripRuleRow("r-mkcol", "MKCOL", "/api/folders", TimeStripActionKind.Delay, DelayMs: 50)));
        Assert.False(vm.AddRule(new TimeStripRuleRow("r-purge", "PURGE", "/cache", TimeStripActionKind.Drop)));
        Assert.True(vm.AddRule(new TimeStripRuleRow("r-read", "GET", "/api/items", TimeStripActionKind.Delay, DelayMs: 100)));
        Assert.True(vm.AddRule(new TimeStripRuleRow("r-head", "HEAD", "/api/items", TimeStripActionKind.Drop)));
        Assert.True(vm.AddRule(new TimeStripRuleRow("r-opt", "OPTIONS", "/api/items", TimeStripActionKind.Drop)));

        vm.SetTrustLevel(TimeStripTrustLevel.Owned);
        Assert.True(vm.AddRule(new TimeStripRuleRow("r-dup", "POST", "/api/orders", TimeStripActionKind.Duplicate)));
        Assert.Equal(4, vm.Rules.Count);
        Assert.False(vm.HasRefusal);
    }

    [Fact]
    public void Tracks_uncovered_flows_accurate_barrier_release_and_proportional_bar_widths()
    {
        List<string> releasedIds = [];
        var vm = new TimeStripViewModel(id =>
        {
            releasedIds.Add(id);
            return string.Equals(id, "checkout-b1", StringComparison.Ordinal) ? 1 : 2;
        });
        vm.SetTrustLevel(TimeStripTrustLevel.Owned);
        vm.SetHeldCount(3);

        vm.RecordFlow(new TimeStripFlowRow("f1", "GET", "/api/items", 40.0, IsUncovered: false, "200"));
        vm.RecordFlow(new TimeStripFlowRow("f2", "POST", "https://external.example.test/beacon", 200.0, IsUncovered: true, "Uncovered"));

        Assert.Equal(1, vm.UncoveredCount);
        Assert.True(vm.HasUncovered);
        Assert.True(TimeStripViewModel.ProportionalBarWidth(200.0, 200.0) > TimeStripViewModel.ProportionalBarWidth(40.0, 200.0));

        Assert.Equal(1, vm.ReleaseBarrier("checkout-b1"));
        Assert.Equal(2, vm.HeldCount);
        Assert.Equal(2, vm.ReleaseBarrier("checkout-b2"));
        Assert.Equal(0, vm.HeldCount);
        Assert.Equal(["checkout-b1", "checkout-b2"], releasedIds, StringComparer.Ordinal);
    }
}
