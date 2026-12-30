using Aw.Kernel.Testing;
using Aw.Sindri.Ui.ViewModels.Workshop;

namespace Aw.Sindri.Ui.Tests.Workshop;

/// <summary>Multiverse view model: 2–3 branch loading, Master Driver click-to-switch, safe pause banner, and divergences.</summary>
[Lane(TestLane.Unit)]
public sealed class MultiverseViewModelTests
{
    [Fact]
    public void Loads_2_to_3_branch_worlds_rejects_out_of_range_counts_and_switches_master()
    {
        var vm = new MultiverseViewModel();

        Assert.False(vm.LoadWorlds([("w1", "main", "Main")]));
        Assert.True(vm.HasError);
        Assert.False(vm.CanDispatch);

        Assert.True(vm.LoadWorlds([("w1", "main", "Base"), ("w2", "fix/idempotent", "Fix"), ("w3", "exp/queue", "Exp")]));
        Assert.False(vm.HasError);
        Assert.True(vm.CanDispatch);
        Assert.Equal("w1", vm.MasterWorldId);
        Assert.True(vm.Worlds[0].IsMaster);

        var zoom = vm.ConfigureViewport(1440.0);
        Assert.InRange(zoom, 0.25, 1.0);
        Assert.All(vm.Worlds, w => Assert.Equal(zoom, w.PageZoom));
        Assert.Equal(0.5, vm.ConfigureViewport(double.NaN));
        Assert.Equal(0.5, vm.ConfigureViewport(0.0));

        Assert.True(vm.SwitchMaster("w2"));
        Assert.Equal("w2", vm.MasterWorldId);
        Assert.False(vm.Worlds[0].IsMaster);
        Assert.True(vm.Worlds[1].IsMaster);
    }

    [Fact]
    public void Enters_safe_missing_target_pause_resumes_and_tracks_divergence_highlights()
    {
        var vm = new MultiverseViewModel();
        Assert.True(vm.LoadWorlds([("w1", "main", "Base"), ("w2", "fix/idempotent", "Fix")]));

        vm.PauseForMissingTarget("w2", "fix/idempotent", "testId=place-order");
        Assert.True(vm.IsPaused);
        Assert.False(vm.CanDispatch);
        Assert.Contains("testId=place-order", vm.PausedBanner, StringComparison.Ordinal);
        Assert.Equal("testId=place-order", vm.Worlds[1].MissingAnchor);

        vm.Resume();
        Assert.False(vm.IsPaused);
        Assert.True(vm.CanDispatch);
        Assert.Null(vm.Worlds[1].MissingAnchor);

        vm.UpdateDivergences([new MultiverseDivergenceRow("w2", "fix/idempotent", Diverged: true, "2 orders vs 1 order", -45.0)]);
        Assert.True(vm.HasDivergence);
        Assert.Equal("2 orders vs 1 order", Assert.Single(vm.Divergences).Headline);
    }
}
