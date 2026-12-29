using Aw.RemoteLink.Core;
using Aw.RemoteLink.Testing;
using Aw.Sindri.Ui.Phone.Platform;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Tests.Flows;

/// <summary>A computer the phone knows, and everything that can stop a connect to it.</summary>
[Trait("Lane", "unit")]
public sealed class FailureFlowTests
{
    private readonly PhoneRig _rig = new(new SavedComputer(PhoneRig.Studio, HasKey: true));

    [Fact]
    public void A_refused_read_says_access_ended_without_waiting_for_the_probe() => _rig.Run(async () =>
    {
        var sindri = _rig.Sindri;
        sindri.On("GET /sindri/events", string.Empty);
        await _rig.Known(PhoneRig.Studio);
        await _rig.Tap();
        _ = await _rig.Until<HomeViewModel>();
        await _rig.Until(() => sindri.Calls.Contains("GET /sindri/events", StringComparer.Ordinal));

        _rig.Http.RevokeAll();
        sindri.Refuses = true;
        _rig.Clock.Advance(LiveReads.Again);

        _ = await _rig.Until<FailureViewModel>();
    });

    [Fact]
    public void A_first_read_that_fails_is_made_again_and_the_events_follow() => _rig.Run(async () =>
    {
        var home = await FirstReadFailed();

        Waits.Decisions(_rig.Sindri, risky: false, "DEC-1");
        _rig.Sindri.On("GET /sindri/boards", """{"boards":[]}""");
        _rig.Clock.Advance(TimeSpan.FromMilliseconds(200));

        await _rig.Until(() => _rig.Sindri.Calls.Contains("GET /sindri/events", StringComparer.Ordinal));
        Assert.Equal((null, null, "1"), (Page(home, "Boards").Problem, Page(home, "Needs You").Problem, Page(home, "Needs You").Badge));
    });

    [Fact]
    public void A_phone_removed_before_any_read_worked_says_access_ended() => _rig.Run(async () =>
    {
        _ = await FirstReadFailed();

        _rig.Http.RevokeAll();
        _rig.Sindri.Refuses = true;
        _rig.Clock.Advance(TimeSpan.FromMilliseconds(200));

        _ = await _rig.Until<FailureViewModel>();
    });

    private static IPhoneTab Page(HomeViewModel home, string label) => home.Pages.Single(p => string.Equals(p.Label, label, StringComparison.Ordinal)).Model;

    // Connected while Sindri doesn't answer yet: the tab on the screen says so and no longer loads, and no event stream was asked for.
    private async Task<HomeViewModel> FirstReadFailed()
    {
        _rig.Sindri.On("GET /sindri/events", string.Empty);
        _rig.Sindri.Drop(Waits.Rows);
        _rig.Sindri.Drop("GET /sindri/boards");
        await _rig.Known(PhoneRig.Studio);
        await _rig.Tap();
        var home = await _rig.Until<HomeViewModel>();
        await _rig.Until(() => Page(home, "Boards").Problem is not null && Page(home, "Needs You").Problem is not null);
        Assert.Equal(("Boards", false), (home.Tab, Assert.IsType<BoardsViewModel>(Page(home, "Boards")).IsLoading));
        await Task.Delay(TimeSpan.FromMilliseconds(50), TimeProvider.System, TestContext.Current.CancellationToken);
        Assert.DoesNotContain("GET /sindri/events", _rig.Sindri.Calls, StringComparer.Ordinal);
        return home;
    }

    [Fact]
    public void A_refused_read_keeps_a_phone_the_computer_still_knows() => _rig.Run(async () =>
    {
        var sindri = _rig.Sindri;
        sindri.On("GET /sindri/events", string.Empty);
        await _rig.Known(PhoneRig.Studio);
        await _rig.Tap();
        _ = await _rig.Until<HomeViewModel>();
        await _rig.Until(() => sindri.Calls.Contains("GET /sindri/events", StringComparer.Ordinal));
        var probes = _rig.Http.CredentialsSeen.Count;

        sindri.Refuses = true;
        _rig.Clock.Advance(LiveReads.Again);
        await _rig.Until(() => _rig.Http.CredentialsSeen.Count > probes);

        _ = Assert.IsType<HomeViewModel>(_rig.App.Screen);
        Assert.Equal(LinkPhase.Connected, _rig.LinkPhaseOf(0));
    });

    [Fact]
    public void A_tap_connects_with_the_key_and_asks_nothing() => Flow(async () =>
    {
        await _rig.Tap();
        Assert.True((await _rig.Until<HomeViewModel>()).IsLive);
        Assert.Equal(0, _rig.Transport.PasswordUses);
    });

    [Fact]
    public void Try_again_connects_once_the_computer_answers() => Flow(async () =>
    {
        _rig.Machine.Reachable = false;
        var failure = await Fails("Can't reach studio-mac");
        _rig.Machine.Reachable = true;
        await failure.Buttons[0].Tap.Run();
        _ = await _rig.Until<HomeViewModel>();
    });

    [Fact]
    public void Back_to_the_list_shows_what_went_wrong_on_the_row() => Flow(async () =>
    {
        _rig.Machine.Reachable = false;
        await (await Fails("Can't reach studio-mac")).Back.Run();
        var row = Assert.Single(_rig.On<ComputersViewModel>().Rows);
        Assert.Equal(("joi@studio-mac.local · asleep or off", PhoneTone.Warning), (row.Line, row.Tone));
    });

    [Fact]
    public void Sindri_starts_only_on_a_tap() => Flow(async () =>
    {
        _rig.Machine.SindriRunning = false;
        var failure = await Fails("Sindri isn't running on studio-mac");
        Assert.DoesNotContain(SindriCommands.Start, _rig.Transport.Commands, StringComparer.Ordinal);
        var start = failure.Buttons[0].Tap.Run();
        await _rig.Until(() => _rig.Transport.Commands.Contains(SindriCommands.Start, StringComparer.Ordinal));
        _rig.Machine.SindriRunning = true;
        await _rig.Until(() => _rig.App.Screen is HomeViewModel, clock: true);
        await start;
    });

    [Fact]
    public void The_install_steps_can_be_copied() => Flow(async () =>
    {
        _rig.Machine.SindriInstalled = false;
        var failure = await Fails("Sindri isn't installed on studio-mac");
        await failure.Buttons.Single(static b => b.Button.Action == FailureAction.CopyInstallSteps).Tap.Run();
        Assert.Contains("./setup.sh", _rig.Clipboard.Text, StringComparison.Ordinal);
        Assert.Same(failure, _rig.App.Screen);
        Assert.Equal(PhoneLabels.Copied, failure.Note);
        Assert.Contains((PhoneLabels.Copied, false), _rig.System.Announced);
    });

    [Fact]
    public void Install_steps_that_cannot_be_copied_say_so() => Flow(async () =>
    {
        (_rig.Machine.SindriInstalled, _rig.Clipboard.Refuse) = (false, true);
        var failure = await Fails("Sindri isn't installed on studio-mac");
        await failure.Buttons.Single(static b => b.Button.Action == FailureAction.CopyInstallSteps).Tap.Run();
        Assert.Equal(PhoneLabels.StepsNotCopied, failure.Note);
        Assert.Contains((PhoneLabels.StepsNotCopied, true), _rig.System.Announced);
        Assert.Null(_rig.Clipboard.Text);
    });

    [Fact]
    public void A_changed_fingerprint_needs_two_taps_and_shows_old_and_new() => Flow(async () =>
    {
        var old = _rig.Machine.HostKey.Sha256;
        _rig.Machine.HostKey = _rig.Machine.HostKey with { Sha256 = "anotherfingerprint" };
        var failure = await Fails("studio-mac's fingerprint changed");
        Assert.Equal(0, _rig.Transport.SessionsOpened);
        await failure.Buttons[0].Tap.Run();
        var compare = await _rig.Until<FingerprintViewModel>();
        Assert.True(compare.IsChanged);
        Assert.Equal((old, "anotherfingerprint"), (compare.Seen.OldSha256, compare.Seen.Sha256));
        await compare.Trust.Run();
        _ = await _rig.Until<HomeViewModel>();
    });

    [Fact]
    public void Another_sindri_install_is_used_only_after_the_second_tap() => Flow(async () =>
    {
        await ConnectThenSwapInstall();
        var failure = await Fails("This isn't the studio-mac this phone knows");
        await failure.Buttons.Single(static b => b.Button.Action == FailureAction.UseNewInstall).Tap.Run();
        var confirm = _rig.On<NewInstallViewModel>();
        Assert.Contains(FakeComputer.FirstInstall.Value, confirm.Detail, StringComparison.Ordinal);
        Assert.Contains(FakeComputer.OtherInstall.Value, confirm.Detail, StringComparison.Ordinal);
        Assert.Equal(1, _rig.Machine.PairsMinted);
        await confirm.Use.Run();
        _ = await _rig.Until<HomeViewModel>();
        Assert.Equal(2, _rig.Machine.PairsMinted);
    });

    [Fact]
    public void Dont_connect_goes_back_and_changes_nothing() => Flow(async () =>
    {
        await ConnectThenSwapInstall();
        var failure = await Fails("This isn't the studio-mac this phone knows");
        await failure.Buttons[0].Tap.Run();
        _ = _rig.On<ComputersViewModel>();
        Assert.Equal(1, _rig.Machine.PairsMinted);
    });

    [Fact]
    public void A_phone_whose_access_ended_pairs_again_only_on_a_tap() => Flow(async () =>
    {
        await _rig.Tap();
        _ = await _rig.Until<HomeViewModel>();
        _rig.Http.RevokeAll();
        var failure = await _rig.Until<FailureViewModel>(clock: true);
        Assert.Equal("This phone's access ended", failure.Title);
        Assert.Equal(1, _rig.Machine.PairsMinted);
        await failure.Buttons[0].Tap.Run();
        _ = await _rig.Until<HomeViewModel>();
        Assert.Equal(2, _rig.Machine.PairsMinted);
    });

    [Fact]
    public void A_computer_that_lost_the_key_asks_for_the_password_with_the_rest_filled() => Flow(async () =>
    {
        _rig.Machine.AuthorizedKeys = string.Empty;
        var failure = await Fails("studio-mac no longer knows this phone");
        await failure.Buttons[0].Tap.Run();
        var form = await _rig.Until<ComputerFormViewModel>();
        Assert.Equal((FormMode.Password, "studio-mac.local", "joi"), (form.Mode, form.Host, form.User));
        _rig.TypePassword(form);
        await form.Submit.Run();
        _ = await _rig.Until<HomeViewModel>();
        _ = Assert.Single(_rig.Store.Data.Computers);
    });

    [Fact]
    public void A_phone_that_asks_for_the_local_network_opens_its_settings() => Flow(async () =>
    {
        (_rig.Machine.Reachable, _rig.System.AsksForLocalNetwork) = (false, true);
        await (await Fails("Can't reach studio-mac")).Buttons.Single(static b => b.Button.Action == FailureAction.OpenSettings).Tap.Run();
        Assert.Equal(1, _rig.System.SettingsOpened);
    });

    private void Flow(Func<Task> flow) => _rig.Run(async () =>
    {
        await _rig.Known(PhoneRig.Studio);
        await flow();
    });

    private async Task ConnectThenSwapInstall()
    {
        await _rig.Tap();
        await (await _rig.Until<HomeViewModel>()).OpenComputers.Run();
        await _rig.App.Session.StopAll();
        _rig.Machine.Install = FakeComputer.OtherInstall;
    }

    private async Task<FailureViewModel> Fails(string title)
    {
        await _rig.Tap();
        var failure = await _rig.Until<FailureViewModel>();
        Assert.Equal(title, failure.Title);
        return failure;
    }
}
