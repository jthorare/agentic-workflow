using Aw.RemoteLink.Core;
using Aw.Sindri.Ui.Phone.Platform;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Tests.Flows;

[Trait("Lane", "unit")]
public sealed partial class NoticeTapFlowTests
{
    private const string Unknown = "ffffffffffffffffffffffffffffffff";

    private readonly PhoneRig _rig = new(new SavedComputer(PhoneRig.Studio, HasKey: true));

    [Fact]
    public void A_tap_opens_that_computer_on_Needs_You() => _rig.Run(async () =>
    {
        var note = await Install();

        await _rig.App.Tapped(note);

        await OnNeedsYou();
    });

    [Fact]
    public void A_tap_on_another_tab_goes_to_Needs_You() => _rig.Run(async () =>
    {
        var note = await Install();
        await _rig.Tap();
        var home = await _rig.Until<HomeViewModel>();
        await _rig.Until(() => home.IsLive);
        home.Tab = home.Pages.First(static p => p.Model is not NeedsYouViewModel).Label;

        await _rig.App.Tapped(note);

        await OnNeedsYou();
    });

    [Fact]
    public void Two_taps_dial_the_computer_once() => _rig.Run(async () =>
    {
        var note = await Install();
        var before = _rig.Transport.SignIns.Count;

        await Task.WhenAll(_rig.App.Tapped(note), _rig.App.Tapped(note));

        await OnNeedsYou();
        Assert.Equal(before + 1, _rig.Transport.SignIns.Count);
    });

    [Fact]
    public void A_locked_app_asks_first_and_then_opens_Needs_You() => UiPump.Run(async () =>
    {
        _rig.Store.Data = _rig.Store.Data with { LockOn = true };
        var note = await Install();

        await _rig.App.Tapped(note);

        var locked = _rig.On<LockViewModel>();
        Assert.Equal(LinkPhase.Idle, _rig.LinkPhaseOf(0));
        await locked.Unlock.Run();
        await OnNeedsYou();
    });

    [Fact]
    public void A_cancelled_lock_keeps_the_lock_and_dials_nothing() => UiPump.Run(async () =>
    {
        _rig.Store.Data = _rig.Store.Data with { LockOn = true };
        _rig.Lock.Passes = false;
        var note = await Install();

        await _rig.App.Tapped(note);
        await _rig.On<LockViewModel>().Unlock.Run();

        Assert.IsType<LockViewModel>(_rig.App.Screen);
        Assert.Equal(LinkPhase.Idle, _rig.LinkPhaseOf(0));
    });

    [Fact]
    public void A_tap_is_forgotten_when_the_app_leaves_before_the_lock_is_passed() => UiPump.Run(async () =>
    {
        _rig.Store.Data = _rig.Store.Data with { LockOn = true };
        var note = await Install();
        await _rig.App.Tapped(note);

        await _rig.App.Leave();
        await _rig.App.Return();
        await _rig.On<LockViewModel>().Unlock.Run();

        Assert.IsType<ComputersViewModel>(_rig.App.Screen);
    });

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("<b>odd</b>")]
    public void Content_the_phone_does_not_know_is_ignored(string? note) => _rig.Run(async () =>
    {
        _ = await Install();

        await _rig.App.Tapped(note);

        Assert.Equal(string.Empty, _rig.On<ComputersViewModel>().TapLine);
        Assert.Equal(LinkPhase.Idle, _rig.LinkPhaseOf(0));
    });

    [Fact]
    public void A_tap_from_a_computer_the_phone_does_not_know_says_so_on_Computers() => _rig.Run(async () =>
    {
        _ = await Install();

        await _rig.App.Tapped(Unknown);

        var list = _rig.On<ComputersViewModel>();
        Assert.Equal("This phone can't tell which computer that notification is from.", list.TapLine);
        Assert.Contains((list.TapLine, false), _rig.System.Announced);
        Assert.Equal(LinkPhase.Idle, _rig.LinkPhaseOf(0));
    });

    [Fact]
    public void A_tap_from_a_saved_computer_whose_keychain_entry_cannot_be_read_does_not_call_it_unknown() => _rig.Run(async () =>
    {
        var note = await Install();
        _rig.Secrets.Refuses = true;

        await _rig.App.Tapped(note);

        Assert.Equal("This phone can't tell which computer that notification is from.", _rig.On<ComputersViewModel>().TapLine);
    });

    [Fact]
    public void A_tap_from_a_removed_computer_says_so_on_Computers() => _rig.Run(async () =>
    {
        var note = await Install();
        var list = _rig.On<ComputersViewModel>();
        await list.ToggleEdit.Run();
        await _rig.Tap();
        await _rig.On<ComputerFormViewModel>().Remove.Run();
        await _rig.On<RemoveComputerViewModel>().RemoveHereOnly.Run();

        await _rig.App.Tapped(note);

        Assert.Equal("That notification is from a computer you removed from this phone.", _rig.On<ComputersViewModel>().TapLine);
    });

    [Fact]
    public void A_computer_that_cannot_be_reached_is_named_on_Computers() => _rig.Run(async () =>
    {
        var note = await Install();
        _rig.Machine.Reachable = false;

        await _rig.App.Tapped(note);

        Assert.Equal("Can't reach studio-mac. Tap it to try again.", _rig.On<ComputersViewModel>().TapLine);
    });

    [Fact]
    public void A_tap_leaves_a_form_being_filled_in_as_it_is() => _rig.Run(async () =>
    {
        var note = await Install();
        await _rig.On<ComputersViewModel>().Add.Run();
        var form = _rig.On<ComputerFormViewModel>();
        form.Name = "half typed";

        await _rig.App.Tapped(note);

        Assert.Same(form, _rig.App.Screen);
        Assert.Equal("half typed", form.Name);
        Assert.Equal($"That notification is from {PhoneRig.Studio.Name}. It wasn't opened because this page is open.", form.TapLine);
        Assert.Contains((form.TapLine, false), _rig.System.Announced);
        Assert.Equal(LinkPhase.Idle, _rig.LinkPhaseOf(0));
    });

    [Fact]
    public void The_banner_is_left_out_only_on_that_computers_Needs_You() => _rig.Run(async () =>
    {
        var note = await Install();
        Assert.False(await _rig.App.Covers(note));

        await _rig.App.Tapped(note);
        var home = await OnNeedsYou();

        Assert.True(await _rig.App.Covers(note));
        Assert.False(await _rig.App.Covers(Unknown));
        home.Tab = home.Pages.First(static p => p.Model is not NeedsYouViewModel).Label;
        Assert.False(await _rig.App.Covers(note));
    });

    // The computer and the phone are paired, as after an earlier run; its note carries the install id.
    private async Task<string> Install()
    {
        await _rig.Paired(PhoneRig.Studio);
        var stored = await _rig.Secrets.Load(PhoneRig.Studio.Id, CancellationToken.None);
        return stored.Paired!.Install.Value;
    }

    private async Task<HomeViewModel> OnNeedsYou()
    {
        var home = await _rig.Until<HomeViewModel>();
        await _rig.Until(() => home.ShowsNeedsYou && home.IsLive);
        return home;
    }
}
