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
    public void A_refused_read_says_access_ended_without_waiting_for_the_probe() => Reading(async sindri =>
    {
        _rig.Http.RevokeAll();
        sindri.Refuses = true;
        _rig.Clock.Advance(LiveReads.Again);

        _ = await _rig.Until<FailureViewModel>();
    });

    [Fact]
    public void A_refused_read_keeps_a_phone_the_computer_still_knows() => Reading(async sindri =>
    {
        var probes = _rig.Http.CredentialsSeen.Count;

        sindri.Refuses = true;
        _rig.Clock.Advance(LiveReads.Again);
        await _rig.Until(() => _rig.Http.CredentialsSeen.Count > probes);

        _ = Assert.IsType<HomeViewModel>(_rig.App.Screen);
        Assert.Equal(LinkPhase.Connected, _rig.LinkPhaseOf(0));
    });

    // Connected, with Sindri's answers canned and the live reads waiting for their next round. The app takes the answers when it is first used.
    private void Reading(Func<CannedSindri, Task> flow)
    {
        using var sindri = new CannedSindri();
        sindri.On("GET /sindri/events", string.Empty);
        _rig.Sindri = sindri;
        _rig.Run(async () =>
        {
            await _rig.Known(PhoneRig.Studio);
            await _rig.Tap();
            _ = await _rig.Until<HomeViewModel>();
            await _rig.Until(() => sindri.Calls.Contains("GET /sindri/events", StringComparer.Ordinal));
            await flow(sindri);
        });
    }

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
