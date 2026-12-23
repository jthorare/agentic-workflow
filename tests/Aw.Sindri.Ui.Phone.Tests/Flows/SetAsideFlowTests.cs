using Aw.Sindri.Ui.Phone.Platform;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Tests.Flows;

[Trait("Lane", "unit")]
public sealed class SetAsideFlowTests
{
    private readonly PhoneRig _rig = new();

    [Fact]
    public void Computers_that_could_not_be_read_are_said_until_the_person_has_seen_it()
    {
        _rig.Store.Data = PhoneData.New with { SetAside = "computers.unreadable-20260101-000000.json" };
        _rig.Run(async () =>
        {
            var list = _rig.On<ComputersViewModel>();
            Assert.Contains("couldn't be read", list.SetAsideLine, StringComparison.Ordinal);
            Assert.Contains("computers.unreadable-20260101-000000.json", list.SetAsideLine, StringComparison.Ordinal);
            await list.SeenSetAside.Run();
            Assert.False(_rig.On<ComputersViewModel>().HasSetAside);
            Assert.Null(_rig.Store.Data.SetAside);
        });
    }

    [Fact]
    public void A_first_start_says_nothing_about_a_file() => _rig.Run(() =>
    {
        Assert.False(_rig.On<ComputersViewModel>().HasSetAside);
        return Task.CompletedTask;
    });
}
