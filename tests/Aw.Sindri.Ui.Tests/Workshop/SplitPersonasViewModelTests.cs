using Aw.Kernel.Testing;
using Aw.Sindri.Ui.ViewModels.Workshop;

namespace Aw.Sindri.Ui.Tests.Workshop;

/// <summary>Split Personas view model: isolated side-by-side cookie/storage partitions and focus switching.</summary>
[Lane(TestLane.Unit)]
public sealed class SplitPersonasViewModelTests
{
    [Fact]
    public void Isolates_cookies_and_storage_between_side_by_side_personas()
    {
        var vm = new SplitPersonasViewModel();

        Assert.True(vm.AddPersona("admin", "Admin", "store-admin"));
        Assert.True(vm.AddPersona("buyer", "Buyer", "store-buyer"));
        Assert.Equal("admin", vm.ActivePersonaId);

        Assert.True(vm.SetCookie("admin", "auth", "a-token"));
        Assert.True(vm.SetCookie("buyer", "auth", "b-token"));
        Assert.True(vm.SetStorageItem("buyer", "cart", "3"));

        Assert.Equal("a-token", vm.GetCookie("admin", "auth"));
        Assert.Equal("a-token", vm.GetCookie("admin", " auth "));
        Assert.Null(vm.GetCookie("admin", "  "));
        Assert.Equal("b-token", vm.GetCookie("buyer", "auth"));
        Assert.Null(vm.GetStorageItem("admin", "cart"));
        Assert.Equal("3", vm.GetStorageItem("buyer", " cart "));
        Assert.Null(vm.GetStorageItem("buyer", "  "));
        Assert.Equal((1, 0), (vm.Panes[0].CookieCount, vm.Panes[0].StorageCount));
        Assert.Equal((1, 1), (vm.Panes[1].CookieCount, vm.Panes[1].StorageCount));

        Assert.True(vm.ClearPersonaSession("admin"));
        Assert.Null(vm.GetCookie("admin", "auth"));
        Assert.Equal("b-token", vm.GetCookie("buyer", "auth"));
    }

    [Fact]
    public void Rejects_duplicate_storage_keys_and_switches_focus_cleanly()
    {
        var vm = new SplitPersonasViewModel();

        Assert.True(vm.AddPersona("p1", "User 1", "partition-1"));
        Assert.False(vm.AddPersona("p2", "User 2", "PARTITION-1"));
        Assert.True(vm.HasError);

        Assert.True(vm.AddPersona("p2", "User 2", "partition-2"));
        Assert.False(vm.HasError);

        Assert.True(vm.SelectPersona("p2"));
        Assert.Equal("p2", vm.ActivePersonaId);
        Assert.True(vm.Panes[1].IsActive);
        Assert.False(vm.Panes[0].IsActive);

        Assert.True(vm.RemovePersona("p2"));
        Assert.Equal("p1", vm.ActivePersonaId);
        _ = Assert.Single(vm.Panes);
    }
}
