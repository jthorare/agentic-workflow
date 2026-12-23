using Aw.RemoteLink.Core;
using Aw.RemoteLink.Testing;
using Aw.Sindri.Ui.Phone.Platform;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>Every screen of the app, by the name of its mockup.</summary>
internal static class Screens
{
    private static readonly HostKeySeen _first = new("ssh-ed25519", "nThbg6kXUpJWGl7E1IGOCspRomTxdCARLviKw6E5SY8", 256, IsChanged: false);

    private static readonly Dictionary<string, Func<ObservableObject>> _all = new(StringComparer.Ordinal)
    {
        ["1-computers"] = () => List(
            new ComputerRow("studio-mac", "joi@studio-mac.local · connected", PhoneTone.Ok, Nothing()),
            new ComputerRow("devbox", "dev@192.168.1.20 · last connected yesterday", PhoneTone.Neutral, Nothing()),
            new ComputerRow("work laptop", "joi@work-mbp.local · asleep or off", PhoneTone.Warning, Nothing())),
        ["1b-computers-empty"] = () => List(),
        ["2-add-computer"] = () => Form(FormMode.Add, "studio-mac.local"),
        ["2r-add-computer-pasted"] = () => Form(FormMode.Add, "ssh joi@studio-mac.local -p 2222"),
        ["2c-edit-computer"] = () => Form(FormMode.Edit, "studio-mac.local"),
        ["2b-use-a-key"] = () => new KeyLineViewModel(
            PhoneRig.Studio, "ecdsa-sha2-nistp256 AAAAE2VjZHNhLXNoYTItbmlzdHAyNTYAAAAIbmlzdHAyNTYAAABBBQx7k= sindri-phone:studio", new MemoryClipboard(), Wait, Skip),
        ["3-fingerprint"] = () => new FingerprintViewModel(PhoneRig.Studio, _first, Wait, Wait),
        ["3b-fingerprint-changed"] = () => new FingerprintViewModel(
            PhoneRig.Studio, _first with { IsChanged = true, OldType = "ssh-ed25519", OldSha256 = "Qx7kUpJWGl7E1IGOnThbg6kXCspRomTxdCARLviKw6E" }, Wait, Wait),
        ["4-connecting"] = Connecting,
        ["4b-home-reconnecting"] = () => Home(LinkState.Reconnecting(1)),
        ["4c-home-lost"] = () => Home(LinkState.Failed(LinkFailure.ConnectionLost, "the network changed.")),
        ["6-home"] = () => Home(LinkState.Connected(7415)),
        ["5.1-wrong-password"] = () => Failure(LinkFailure.WrongPassword),
        ["5.2-refused"] = () => Failure(LinkFailure.ConnectionRefused),
        ["5.3-unreachable"] = () => Failure(LinkFailure.Unreachable),
        ["5.4-not-installed"] = () => Failure(LinkFailure.SindriNotInstalled),
        ["5.5-not-running"] = () => Failure(LinkFailure.SindriNotRunning),
        ["5.6-fingerprint-changed"] = () => Failure(LinkFailure.HostKeyChanged),
        ["5.7-access-ended"] = () => Failure(LinkFailure.AccessEnded),
        ["5.8-key-gone"] = () => Failure(LinkFailure.KeyRejected),
        ["5.9-keys-only"] = () => Failure(LinkFailure.PasswordsNotAllowed),
        ["5.10-key-refused"] = () => Failure(LinkFailure.KeyRejectedAfterInstall),
        ["5.11-another-install"] = () => Failure(LinkFailure.ComputerChanged),
        ["5.11a-another-install-after-password"] = () => Failure(LinkFailure.ComputerChanged, sent: PasswordTrace.Sent),
        ["5.11b-use-new-install"] = () => new NewInstallViewModel(
            "studio-mac", "This phone knows install 0123456789abcdef0123456789abcdef. fedcba9876543210fedcba9876543210 answers now.", Wait, Skip),
        ["5.12-no-tunnels"] = () => Failure(LinkFailure.ForwardingRefused),
        ["5.13-local-network"] = () => Failure(LinkFailure.Unreachable, localNetworkDenied: true),
        ["5.14-remote-off"] = () => Failure(LinkFailure.RemoteOff),
        ["5.15-other"] = () => Failure(LinkFailure.Other),
        ["11-remove"] = () => Remove(problem: null),
        ["11b-remove-failed"] = () => Remove(KeyRemovalText.WhyNot(PhoneRig.Studio, LinkState.Failed(LinkFailure.Other, "removing the key failed: can't read /Users/joi/.ssh/authorized_keys"))),
        ["11c-remove-key-elsewhere"] = () => Remove(PhoneLabels.KeysElsewhere(PhoneRig.Studio, [new KeyLeft("joi", "studio-mac.local", FakeComputer.OtherInstall.Value)]), elsewhere: true),
        ["11d-other-install-key-off"] = () => Told(KeyRemovalText.OffOther(PhoneRig.Studio)),
        ["11e-other-install-key-maybe"] = () => Told(KeyRemovalText.MaybeOnOther(PhoneRig.Studio, KeyRemovalText.Stopped)),
        ["L1-locked"] = () => new LockViewModel("Face ID", asks: true, static _ => Task.CompletedTask),
        ["L2-cover"] = () => new LockViewModel("Face ID", asks: false, static _ => Task.CompletedTask),
        ["L3-lock-settings"] = () => new LockSettingsViewModel(on: true, TimeSpan.FromMinutes(5), static (_, _) => Task.FromResult<string?>(null), Skip),
    };

    internal static IEnumerable<string> Names => _all.Keys;

    internal static ObservableObject Make(string name) => _all[name]();

    private static Task Wait() => Task.CompletedTask;

    private static void Skip()
    {
    }

    private static PhoneCommand Nothing() => new(Skip);

    private static ComputersViewModel List(params ComputerRow[] rows)
    {
        var list = new ComputersViewModel(Skip, Skip, Skip, Skip);
        list.Show(rows, "After 5 minutes", setAside: null);
        return list;
    }

    private static ComputerFormViewModel Form(FormMode mode, string host) =>
        new(mode, PhoneRig.Studio, new OneTimePassword(), new FormActions(static _ => Task.CompletedTask, static _ => Task.CompletedTask, Skip, Skip)) { Host = host };

    private static ConnectingViewModel Connecting()
    {
        var view = new ConnectingViewModel(PhoneRig.Studio, Wait);
        view.Follow(LinkPhase.CheckingSindri);
        return view;
    }

    private static HomeViewModel Home(LinkState state)
    {
        var home = new HomeViewModel(PhoneRig.Studio, Wait, Skip);
        home.Follow(state);
        return home;
    }

    private static RemoveComputerViewModel Remove(string? problem, bool elsewhere = false)
    {
        var told = problem is null || elsewhere ? problem : PhoneLabels.KeyNotConfirmed(PhoneRig.Studio, problem);
        var view = new RemoveComputerViewModel(PhoneRig.Studio, hasKey: true, _ => Task.FromResult(told), Wait, Wait);
        if (told is not null)
        {
            view.Remove.Execute(parameter: null);
        }

        return view;
    }

    private static FailureViewModel Told(FailureCard card) => new("studio-mac", card, static _ => Task.CompletedTask, Skip);

    private static FailureViewModel Failure(LinkFailure failure, bool localNetworkDenied = false, PasswordTrace sent = PasswordTrace.None) =>
        new("studio-mac", FailureText.For(failure, PhoneRig.Studio, detail: null, localNetworkDenied, sent), static _ => Task.CompletedTask, Skip);
}
