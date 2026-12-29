using Aw.RemoteLink.Core;
using Aw.RemoteLink.Testing;
using Aw.Sindri.Ui.Phone.Mate;
using Aw.Sindri.Ui.Phone.Platform;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Tests.Flows;

/// <summary>A tap met by a link that is gone, a computer saved twice, an app that is away, typed text, and a computer without a key.</summary>
public sealed partial class NoticeTapFlowTests
{
    [Fact]
    public void A_banner_is_shown_when_the_connection_is_gone() => _rig.Run(async () =>
    {
        var note = await Install();
        await _rig.App.Tapped(note);
        var home = await OnNeedsYou();
        _rig.Machine.Reachable = false;
        _rig.Transport.Drop();
        await _rig.Until(() => !home.IsLive);

        Assert.False(await _rig.App.Covers(note));
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_tap_that_is_overtaken_by_leaving_the_app_is_not_spoken(bool formIsOpen) => _rig.Run(async () =>
    {
        var note = await Install();
        if (formIsOpen)
        {
            await _rig.On<ComputersViewModel>().Add.Run();
        }

        var left = Task.CompletedTask;
        _rig.Secrets.Reading = () =>
        {
            _rig.Secrets.Reading = null;
            left = _rig.App.Leave();
        };

        await _rig.App.Tapped(formIsOpen ? note : Unknown);
        await left;

        Assert.Empty(_rig.System.Announced);
    });

    [Fact]
    public void Needs_You_claims_nothing_while_the_link_is_down() => _rig.Run(async () =>
    {
        Waits.Decisions(_rig.Sindri, risky: false);
        var note = await Install();
        await _rig.App.Tapped(note);
        var home = await OnNeedsYou();
        var tab = home.Pages.Select(static p => p.Model).OfType<NeedsYouViewModel>().Single();
        await _rig.Until(() => tab.IsEmpty);
        _rig.Machine.Reachable = false;

        _rig.Transport.Drop();
        await _rig.Until(() => !home.IsLive);

        Assert.False(tab.IsEmpty);
        _rig.Machine.Reachable = true;
        await _rig.Until(() => home.IsLive && tab.IsEmpty, clock: true);
    });

    [Fact]
    public void A_tap_dials_again_after_the_retries_ran_out() => _rig.Run(async () =>
    {
        var note = await Install();
        await _rig.App.Tapped(note);
        var home = await OnNeedsYou();
        _rig.Machine.Reachable = false;
        _rig.Transport.Drop();
        await _rig.Until(() => home.CanRetry, clock: true);
        _rig.Machine.Reachable = true;

        await _rig.App.Tapped(note);

        _ = await OnNeedsYou();
    });

    [Fact]
    public void A_computer_saved_twice_is_opened_by_the_entry_in_use() => _rig.Run(async () =>
    {
        _rig.Store.Data = _rig.Store.Data with { Computers = [new SavedComputer(PhoneRig.Studio, HasKey: true), new SavedComputer(PhoneRig.Work, HasKey: true)] };
        var note = await Install();
        await _rig.Paired(PhoneRig.Work);
        await _rig.Tap(1);
        var home = await _rig.Until<HomeViewModel>();
        await _rig.Until(() => home.IsLive);

        await _rig.App.Tapped(note);

        Assert.Same(home, _rig.App.Screen);
        Assert.True(home.ShowsNeedsYou);
        Assert.Equal(LinkPhase.Idle, _rig.LinkPhaseOf(0));
    });

    [Fact]
    public void A_tap_while_the_app_is_away_is_followed_on_the_return() => _rig.Run(async () =>
    {
        var note = await Install();
        await _rig.App.Leave();
        await _rig.App.Tapped(note);
        Assert.Equal(LinkPhase.Idle, _rig.LinkPhaseOf(0));

        await _rig.App.Return();

        _ = await OnNeedsYou();
    });

    [Fact]
    public void A_tap_after_a_new_name_shows_it_and_dials_nothing() => _rig.Run(async () =>
    {
        var note = await ConnectedThenRenamed();
        var opens = _rig.Transport.Opens;

        await _rig.App.Tapped(note);

        var home = await OnNeedsYou();
        Assert.Equal(("den mac", opens), (home.Name, _rig.Transport.Opens));
    });

    [Fact]
    public void A_password_entered_after_a_new_name_and_a_lost_key_keeps_that_name() => _rig.Run(async () =>
    {
        var note = await ConnectedThenRenamed();
        await _rig.App.Tapped(note);
        _ = await OnNeedsYou();
        _rig.Machine.AuthorizedKeys = string.Empty;
        _rig.Transport.Drop();
        var failure = await _rig.Until<FailureViewModel>(clock: true);

        await failure.Buttons[0].Tap.Run();
        var form = _rig.On<ComputerFormViewModel>();
        _rig.TypePassword(form);
        await form.Submit.Run();

        Assert.Equal("den mac", Assert.Single(_rig.Store.Data.Computers).Computer.Name);
    });

    private async Task<string> ConnectedThenRenamed(Func<HomeViewModel, Task>? typed = null)
    {
        var note = await Install();
        await _rig.Tap();
        var home = await _rig.Until<HomeViewModel>();
        await _rig.Until(() => home.IsLive);
        if (typed is not null)
        {
            await typed(home);
        }

        await home.OpenComputers.Run();
        await _rig.On<ComputersViewModel>().ToggleEdit.Run();
        await _rig.Tap();
        var form = _rig.On<ComputerFormViewModel>();
        form.Name = "den mac";
        await form.Submit.Run();
        return note;
    }

    [Fact]
    public void Text_not_sent_to_one_computer_is_not_dropped_for_another() => _rig.Run(async () =>
    {
        _rig.Store.Data = _rig.Store.Data with { Computers = [new SavedComputer(PhoneRig.Studio, HasKey: true), new SavedComputer(PhoneRig.Work, HasKey: true)] };
        var note = await Install();
        await _rig.App.Tapped(note);
        var home = await OnNeedsYou();
        home.Pages.Select(static p => p.Model).OfType<MateTab>().Single().Chat.Draft = "half a sentence";
        var stored = await _rig.Secrets.Load(PhoneRig.Studio.Id, CancellationToken.None);
        await _rig.Secrets.Save(PhoneRig.Work.Id, stored with { Paired = stored.Paired! with { Install = FakeComputer.OtherInstall } }, CancellationToken.None);

        await _rig.App.Tapped(FakeComputer.OtherInstall.Value);

        Assert.Equal(
            "A question waits on work laptop. Opening it drops the text you haven't sent on studio-mac.",
            _rig.On<ComputersViewModel>().TapLine);
        Assert.Equal((LinkPhase.Connected, LinkPhase.Idle), (_rig.LinkPhaseOf(0), _rig.LinkPhaseOf(1)));
    });

    [Fact]
    public void A_computer_without_a_working_key_asks_for_a_sign_in() => _rig.Run(async () =>
    {
        _rig.Store.Data = _rig.Store.Data with { Computers = [new SavedComputer(PhoneRig.Studio)] };
        var note = await Install();

        await _rig.App.Tapped(note);

        Assert.Equal("studio-mac has no key from this phone. Tap it to sign in.", _rig.On<ComputersViewModel>().TapLine);
    });

    [Fact]
    public void A_tap_leaves_the_remove_screen_up() => _rig.Run(async () =>
    {
        var note = await Install();
        await _rig.On<ComputersViewModel>().ToggleEdit.Run();
        await _rig.Tap();
        await _rig.On<ComputerFormViewModel>().Remove.Run();
        var remove = _rig.On<RemoveComputerViewModel>();

        await _rig.App.Tapped(note);

        Assert.Same(remove, _rig.App.Screen);
        Assert.Equal($"That notification is from {PhoneRig.Studio.Name}. It wasn't opened because this page is open.", remove.TapLine);
    });
}
