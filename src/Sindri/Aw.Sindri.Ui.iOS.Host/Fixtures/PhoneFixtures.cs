using Aw.RemoteLink.Core;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Phone.Platform;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Phone.Views;
using Aw.Sindri.Ui.Platform;

namespace Aw.Sindri.Ui.iOS.Host.Fixtures;

/// <summary>Every screen of the app with made-up data, by the name of its mockup. Debug builds show one with AW_PHONE_FIXTURE=name; the screen tests draw all of them.</summary>
internal static partial class PhoneFixtures
{
    private static readonly Computer _studio = new(ComputerId.Create("studio").Value, "studio-mac", "studio-mac.local", "dev");
    private static readonly HostKeySeen _first = new("ssh-ed25519", "nThbg6kXUpJWGl7E1IGOCspRomTxdCARLviKw6E5SY8", 256, IsChanged: false);

    private static readonly Dictionary<string, Func<object>> _all = new(StartFixtures.Screens(Over, PhoneCardFixtures.Screens(Opened, MateFixtures.Screens(static sample => Home(LinkState.Connected(7415), "Mate", new Sample(Mate: sample))))).Concat(SessionFixtures.Screens(Over)).Concat(States()).Concat(Waits()), StringComparer.Ordinal)
    {
        ["1-computers"] = () => List(
            new ComputerRow("studio-mac", "dev@studio-mac.local · connected", PhoneTone.Ok, Nothing()),
            new ComputerRow("devbox", "dev@192.168.1.20 · last connected yesterday", PhoneTone.Neutral, Nothing()),
            new ComputerRow("work laptop", "dev@work-mbp.local · asleep or off", PhoneTone.Warning, Nothing())),
        ["1b-computers-empty"] = () => List(),
        ["1c-computers-tap-note"] = () => TapNoted((ComputersViewModel)Make("1-computers")),
        ["2-add-computer"] = () => Form(FormMode.Add, "studio-mac.local"),
        ["2r-add-computer-pasted"] = () => Form(FormMode.Add, "ssh dev@studio-mac.local -p 2222"),
        ["2c-edit-computer"] = () => Form(FormMode.Edit, "studio-mac.local"),
        ["2t-edit-computer-tapped"] = static () => Tapped(Form(FormMode.Edit, "studio-mac.local")),
        ["2b-use-a-key"] = () => new KeyLineViewModel(
            _studio, "ecdsa-sha2-nistp256 AAAAE2VjZHNhLXNoYTItbmlzdHAyNTYAAAAIbmlzdHAyNTYAAABBBQx7k= sindri-phone:studio", new NoClipboard(), Wait, Skip),
        ["3-fingerprint"] = () => new FingerprintViewModel(_studio, _first, Wait, Wait),
        ["3b-fingerprint-changed"] = () => new FingerprintViewModel(
            _studio, _first with { IsChanged = true, OldType = "ssh-ed25519", OldSha256 = "Qx7kUpJWGl7E1IGOnThbg6kXCspRomTxdCARLviKw6E" }, Wait, Wait),
        ["4-connecting"] = Connecting,
        ["4a-connecting-starting"] = ConnectingStarting,
        ["4b-home-reconnecting"] = () => Home(LinkState.Reconnecting(1)),
        ["4e-home-still-away"] = static () => StillAway(LinkFailure.ConnectionRefused),
        ["4f-home-not-running"] = static () => StillAway(LinkFailure.SindriNotRunning),
        ["4d-home-no-network"] = () => Home(LinkState.Failed(LinkFailure.Unreachable), hasNetwork: false),
        ["4c-home-lost"] = () => Home(LinkState.Failed(LinkFailure.ConnectionLost, "the network changed.")),
        ["6-home"] = () => Home(LinkState.Connected(7415)),
        ["6b-boards-left-behind"] = () => PhoneCardFixtures.LeftBehind(Home(LinkState.Connected(7415))),
        ["6c-boards-icons"] = () => Home(LinkState.Connected(7415), sample: new Sample(Icons: true)),
        ["6d-boards-family"] = () => Home(LinkState.Connected(7415), sample: new Sample(Family: true)),
        ["6e-boards-details"] = () => Home(LinkState.Connected(7415), sample: new Sample(Details: true, Replies: PhoneCardFixtures.Terminal)),
        ["7-needs-you"] = () => Home(LinkState.Connected(7415), "Needs You"),
        ["7f-needs-you-unread"] = () => Home(LinkState.Connected(7415), "Needs You", sample: new Sample(Unread: true)),
        ["7b-needs-you-choices"] = () => Home(LinkState.Connected(7415), "Needs You", sample: new Sample(Offers: true)),
        ["7d-needs-you-refused"] = () => PhoneQuestionFixtures.Refused(Home(LinkState.Connected(7415), "Needs You", sample: new Sample(Offers: true)), "That question has changed. Read it again, then answer."),
        ["7h-needs-you-not-read-again"] = () => NotReadAgain(Home(LinkState.Connected(7415), "Needs You")),
        ["7e-needs-you-changed"] = () => PhoneQuestionFixtures.Changed(Home(LinkState.Connected(7415), "Needs You", sample: new Sample(Offers: true))),
        ["7i-needs-you-chat"] = () => Home(LinkState.Connected(7415), "Needs You", sample: new Sample(Asking: true)),
        ["7c-needs-you-not-sent"] = () => NotSent(Home(LinkState.Connected(7415), "Needs You"), PhoneLabels.ListMoved),
        ["6b-boards-refused"] = () => NotSent(Home(LinkState.Connected(7415)), "This card changed since the board was read. Look at it again, then move it."),
        ["8-live-wall"] = () => Home(LinkState.Connected(7415), "Wall"),
        ["8d-card-terminal"] = static () => CardTerminal("Retry the order export when the bucket is slow"),
        ["8e-card-terminal-80"] = static () => CardTerminal("Retry the order export when the bucket is slow", columns: 80),
        ["8f-terminal-connecting"] = static () => CardTerminal("Retry the order export when the bucket is slow", state: "connecting"),
        ["8g-terminal-ended"] = static () => CardTerminal("Retry the order export when the bucket is slow", state: "ended"),
        ["8h-terminal-full-screen"] = static () => CardTerminal("Retry the order export when the bucket is slow", state: "full-screen"),
        ["8i-terminal-view-only"] = static () => CardTerminal("Retry the order export when the bucket is slow", state: "view-only"),
        ["8c-live-wall-away"] = static () => WallFixtures.Away(Home(LinkState.Connected(7415), "Wall")),
        ["8b-live-wall-older"] = () => Home(LinkState.Connected(7415), "Wall", sample: new Sample(Older: true)),
        ["8j-live-wall-empty"] = () => Home(LinkState.Connected(7415), "Wall", sample: new Sample(Empty: true)),
        ["10-usage"] = () => Home(LinkState.Connected(7415), "Usage"),
        ["10b-usage-unseen"] = () => Home(LinkState.Connected(7415), "Usage", sample: new Sample(Empty: true)),
        ["10c-usage-unread"] = () => Home(LinkState.Connected(7415), "Usage", sample: new Sample(Empty: true, Lanes: "unavailable")),
        ["E1-boards-empty"] = () => Home(LinkState.Connected(7415), sample: new Sample(Empty: true)),
        ["E2-needs-you-empty"] = () => Home(LinkState.Connected(7415), "Needs You", sample: new Sample(Empty: true)),
        ["5.1-wrong-password"] = () => Failure(LinkFailure.WrongPassword),
        ["5.2-refused"] = () => Failure(LinkFailure.ConnectionRefused),
        ["5.3-unreachable"] = () => Failure(LinkFailure.Unreachable),
        ["5.3b-no-network"] = () => Told(FailureText.NoNetwork(connects: true)),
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
        ["5.13-local-network"] = () => Failure(LinkFailure.Unreachable, asksForLocalNetwork: true),
        ["5.14-remote-off"] = () => Failure(LinkFailure.RemoteOff),
        ["5.15-other"] = () => Failure(LinkFailure.Other),
        ["5.16-still-starting"] = () => Failure(LinkFailure.SindriStarting),
        ["5.17-port-closed"] = () => Failure(LinkFailure.PortClosed),
        ["11-remove"] = () => Remove(problem: null),
        ["11f-remove-tapped"] = static () => Tapped(Remove(problem: null)),
        ["11b-remove-failed"] = () => Remove(KeyRemovalText.WhyNot(_studio, LinkState.Failed(LinkFailure.Other, "removing the key failed: can't read /Users/dev/.ssh/authorized_keys"))),
        ["11c-remove-key-elsewhere"] = () => Remove(PhoneLabels.KeysElsewhere(_studio, [new KeyLeft("dev", "studio-mac.local", "fedcba9876543210fedcba9876543210")]), elsewhere: true),
        ["11d-other-install-key-off"] = () => Told(KeyRemovalText.OffOther(_studio)),
        ["11e-other-install-key-maybe"] = () => Told(KeyRemovalText.MaybeOnOther(_studio, KeyRemovalText.Stopped)),
        ["L1-locked"] = () => new LockViewModel("Touch ID", asks: true, static _ => Task.CompletedTask),
        ["L1b-locked-passcode-only"] = () => new LockViewModel(IAppLock.Passcode, asks: true, static _ => Task.CompletedTask),
        ["L2-cover"] = () => new LockViewModel("Touch ID", asks: false, static _ => Task.CompletedTask),
        ["L3-lock-settings"] = () => new LockSettingsViewModel(on: true, TimeSpan.FromMinutes(5), static (_, _) => Task.FromResult<string?>(null), Skip),
        ["L4-notifications"] = static () => Notices(refused: false),
        ["L4b-notifications-refused"] = static () => Notices(refused: true),
    };

    internal static IEnumerable<string> Names => _all.Keys;

    internal static object Make(string name) => _all[name]();

    internal static bool Has(string? name) => name is not null && _all.ContainsKey(name);

    private static Task Wait() => Task.CompletedTask;

    private static void Skip()
    {
    }

    private static PhoneCommand Nothing() => new(Skip);

    private static ComputersViewModel List(params ComputerRow[] rows)
    {
        var list = new ComputersViewModel(Skip, Skip, Skip, Skip, Wait);
        list.Show(rows, "After 5 minutes", setAside: null);
        return list;
    }

    private static ComputerFormViewModel Form(FormMode mode, string host) =>
        new(mode, _studio, new OneTimePassword(), new FormActions(static _ => Task.CompletedTask, static _ => Task.CompletedTask, Skip, Skip)) { Host = host };

    private static ConnectingViewModel ConnectingStarting()
    {
        var view = Connecting();
        view.Follow(LinkState.WaitingForSindri);
        return view;
    }

    private static ConnectingViewModel Connecting()
    {
        var view = new ConnectingViewModel(_studio, Wait);
        view.Follow(LinkPhase.CheckingSindri);
        return view;
    }

    // The page of one card, with what its agent said and did.
    private static HomeViewModel Opened(string replies, string card = "card_1", Action<CardTalk>? then = null)
    {
        return Picked(new Sample(Replies: replies), card, then);
    }

    private static HomeViewModel Picked(Sample sample, string card, Action<CardTalk>? then)
    {
        var home = Home(LinkState.Connected(7415), sample: sample);
        var boards = (BoardsViewModel)home.Pages[0].Model;
        boards.Panes.Pick(card);
        if (boards.Panes.Beside is [PhoneBoardCard { Talk: { } talk }])
        {
            then?.Invoke(talk);
        }

        return home;
    }

    // What the made-up computer answers.
    private sealed partial record Sample(bool Empty = false, bool Offers = false, string Replies = "{}", bool Older = false, string Mate = "talk", string Lanes = "not-set-up", bool Icons = false, bool Family = false, bool Details = false, string? Broken = null, string? Slow = null, bool Many = false, bool Unread = false, bool WallUnread = false, bool Asking = false);

    // A page over the Wall.
    private static HomeViewModel Over(PhonePage page)
    {
        Action<PhonePage>? show = null;
        var home = Home(LinkState.Connected(7415), "Wall", shows: s => show = s);
        // why: as below
        show!(page);
        return home;
    }

    // A card's terminal, over the tabs.
    private static HomeViewModel CardTerminal(string title, int columns = 40, string? state = null)
    {
        Action<PhonePage>? show = null;
        var home = Home(LinkState.Connected(7415), shows: s => show = s);
        // why: the home screen hands its way to show a page to the pages as it is made, above
        show!(WallFixtures.Sheet(title, columns, state));
        return home;
    }

    private static HomeViewModel Home(LinkState state, string tab = "Boards", Sample? sample = null, bool hasNetwork = true, Action<Action<PhonePage>>? shows = null)
    {
        sample ??= new Sample();
#pragma warning disable CA2000 // why: a fixture lives as long as the screen that shows it
        var api = new SindriApiClient(new HttpClient(new Canned(sample.Empty, sample.Offers, sample.Replies, sample.Lanes, sample.Icons) { Family = sample.Family, Details = sample.Details, Case = sample }), new NoToken(), TimeProvider.System);
#pragma warning restore CA2000
        var context = new PhoneTabContext(_studio, api, static () => new Uri("http://127.0.0.1:7415"), new YesOwner(), null!, sample.Details ? new StillClock() : TimeProvider.System, static _ => { });   // why: a fixture answers nothing, so no secret is read; its owner check says yes to every question
        var home = new HomeViewModel(_studio, Wait, Skip, show =>
        {
            shows?.Invoke(show);
            return [.. PhoneTabs.All.Select(k => new PhonePage(k.Label, SampleTab(k.Label, context, sample) ?? k.Make(context), k.View) { Icon = k.Icon, Beside = k.Beside })];
        }, banner: new AwayBanner(hasNetwork: () => hasNetwork));
        foreach (var page in home.Pages)
        {
            page.Model.Reload.Execute(parameter: null);
        }

        home.Tab = tab;
        home.Follow(state);
        return home;
    }

    private static HomeViewModel StillAway(LinkFailure why)
    {
        var home = Home(LinkState.Failed(why));
        // why: a next try long past reads "Trying now", so the picture shows that line and doesn't change with the clock
        home.Follow(LinkState.Reconnecting(6, detail: null, why) with { NextTry = DateTimeOffset.UnixEpoch });
        return home;
    }

    // The tabs that would reach the computer draw made-up data instead.
#pragma warning disable CA2000 // why: a fixture lives as long as the screen that shows it
    private static IPhoneTab? SampleTab(string label, PhoneTabContext context, Sample sample) => label switch
    {
        "Wall" => PhoneTabs.Offer(WallFixtures.Tab(context, sample.Older, sample.Empty, sample.WallUnread), context),
        "Mate" => MateFixtures.Tab(sample.Mate),
        _ => null,
    };
#pragma warning restore CA2000

    // A tap that didn't count, with its reason under the cards.
    private static HomeViewModel NotSent(HomeViewModel home, string why)
    {
        foreach (var page in home.Pages)
        {
            var note = page.Model switch
            {
                NeedsYouViewModel needsYou => needsYou.Refused,
                BoardsViewModel boards => boards.Refused,
                _ => null,
            };
            note?.Text = why;
        }

        return home;
    }

    private sealed class NoToken : IHumanTokenSource
    {
        public string Location => "nowhere";

        public ValueTask<string?> Read(CancellationToken cancellationToken) => new("made-up");
    }

    private sealed class NoClipboard : IClipboard
    {
        public Task<bool> SetText(string text, CancellationToken cancellationToken) => Task.FromResult(true);
    }
}
