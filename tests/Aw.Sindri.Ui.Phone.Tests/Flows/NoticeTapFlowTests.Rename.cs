using Aw.RemoteLink.Core;
using Aw.Sindri.Ui.Phone.LiveWall;
using Aw.Sindri.Ui.Phone.Mate;
using Aw.Sindri.Ui.Phone.Start;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Tests.Flows;

public sealed partial class NoticeTapFlowTests
{
    [Fact]
    public void Typed_text_stays_through_a_new_name_and_a_tap_in_the_list() => _rig.Run(async () =>
    {
        HomeViewModel? before = null;
        _ = await ConnectedThenRenamed(home => Mate(before = home).Chat.Draft = "half a sentence");
        var list = _rig.On<ComputersViewModel>();
        if (list.IsEditing)
        {
            await list.ToggleEdit.Run();
        }

        await _rig.Tap();

        var after = await _rig.Until<HomeViewModel>();
        Assert.Same(before, after);
        Assert.Equal(("den mac", "half a sentence"), (after.Name, Mate(after).Chat.Draft));
    });

    [Fact]
    public void Typed_text_stays_through_a_new_name_and_a_notification_tap() => _rig.Run(async () =>
    {
        HomeViewModel? before = null;
        var note = await ConnectedThenRenamed(home => Mate(before = home).Chat.Draft = "half a sentence");

        await _rig.App.Tapped(note);

        var after = await OnNeedsYou();
        Assert.Same(before, after);
        Assert.Equal("half a sentence", Mate(after).Chat.Draft);
    });

    [Fact]
    public void A_new_name_is_the_one_the_start_form_and_the_banner_show() => _rig.Run(async () =>
    {
        var note = await ConnectedThenRenamed();
        await _rig.App.Tapped(note);
        var home = await OnNeedsYou();

        await home.Pages.Select(static p => p.Model).OfType<PhoneWallViewModel>().Single().StartAgent!.Run();
        var where = Assert.IsType<StartViewModel>(home.Sheet?.Model).Where;
        _rig.Transport.Drop();
        await _rig.Until(() => !home.IsLive);

        Assert.Contains("den mac", where, StringComparison.Ordinal);
        Assert.Contains("den mac", home.Banner, StringComparison.Ordinal);
        Assert.DoesNotContain("studio-mac", where + home.Banner, StringComparison.Ordinal);
    });

    [Fact]
    public void A_new_port_makes_new_tabs() => _rig.Run(async () =>
    {
        await _rig.Paired(PhoneRig.Studio);
        await _rig.Tap();
        var before = await _rig.Until<HomeViewModel>();
        await _rig.Until(() => before.IsLive);
        await before.OpenComputers.Run();
        var list = _rig.On<ComputersViewModel>();
        await list.ToggleEdit.Run();
        await _rig.Tap();
        var form = _rig.On<ComputerFormViewModel>();
        form.Port = "2222";
        await form.Submit.Run();
        await _rig.Until(() => _rig.LinkPhaseOf(0) == LinkPhase.Idle);
        if (list.IsEditing)
        {
            await list.ToggleEdit.Run();
        }

        await _rig.Tap();

        var after = await _rig.Until<HomeViewModel>();
        Assert.NotSame(before, after);
    });

    private static MateTab Mate(HomeViewModel home) => home.Pages.Select(static p => p.Model).OfType<MateTab>().Single();
}
