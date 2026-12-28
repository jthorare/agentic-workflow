using System.Net;
using System.Text;
using Aw.RemoteLink.Core;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Phone.Platform;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Phone.Views;
using Aw.Sindri.Ui.Platform;

namespace Aw.Sindri.Ui.iOS.Host.Fixtures;

/// <summary>Every screen of the app with made-up data, by the name of its mockup. Debug builds show one with AW_PHONE_FIXTURE=name; the screen tests draw all of them.</summary>
internal static class PhoneFixtures
{
    private static readonly Computer _studio = new(ComputerId.Create("studio").Value, "studio-mac", "studio-mac.local", "dev");
    private static readonly HostKeySeen _first = new("ssh-ed25519", "nThbg6kXUpJWGl7E1IGOCspRomTxdCARLviKw6E5SY8", 256, IsChanged: false);

    private static readonly Dictionary<string, Func<object>> _all = new(StartFixtures.Screens(Over, PhoneCardFixtures.Screens(Opened, MateFixtures.Screens(static sample => Home(LinkState.Connected(7415), "Mate", new Sample(Mate: sample))))).Concat(SessionFixtures.Screens(Over)), StringComparer.Ordinal)
    {
        ["1-computers"] = () => List(
            new ComputerRow("studio-mac", "dev@studio-mac.local · connected", PhoneTone.Ok, Nothing()),
            new ComputerRow("devbox", "dev@192.168.1.20 · last connected yesterday", PhoneTone.Neutral, Nothing()),
            new ComputerRow("work laptop", "dev@work-mbp.local · asleep or off", PhoneTone.Warning, Nothing())),
        ["1b-computers-empty"] = () => List(),
        ["2-add-computer"] = () => Form(FormMode.Add, "studio-mac.local"),
        ["2r-add-computer-pasted"] = () => Form(FormMode.Add, "ssh dev@studio-mac.local -p 2222"),
        ["2c-edit-computer"] = () => Form(FormMode.Edit, "studio-mac.local"),
        ["2b-use-a-key"] = () => new KeyLineViewModel(
            _studio, "ecdsa-sha2-nistp256 AAAAE2VjZHNhLXNoYTItbmlzdHAyNTYAAAAIbmlzdHAyNTYAAABBBQx7k= sindri-phone:studio", new NoClipboard(), Wait, Skip),
        ["3-fingerprint"] = () => new FingerprintViewModel(_studio, _first, Wait, Wait),
        ["3b-fingerprint-changed"] = () => new FingerprintViewModel(
            _studio, _first with { IsChanged = true, OldType = "ssh-ed25519", OldSha256 = "Qx7kUpJWGl7E1IGOnThbg6kXCspRomTxdCARLviKw6E" }, Wait, Wait),
        ["4-connecting"] = Connecting,
        ["4a-connecting-starting"] = ConnectingStarting,
        ["4b-home-reconnecting"] = () => Home(LinkState.Reconnecting(1)),
        ["4e-home-still-away"] = StillAway,
        ["4d-home-no-network"] = () => Home(LinkState.Failed(LinkFailure.Unreachable), hasNetwork: false),
        ["4c-home-lost"] = () => Home(LinkState.Failed(LinkFailure.ConnectionLost, "the network changed.")),
        ["6-home"] = () => Home(LinkState.Connected(7415)),
        ["6b-boards-left-behind"] = () => PhoneCardFixtures.LeftBehind(Home(LinkState.Connected(7415))),
        ["6c-boards-icons"] = () => Home(LinkState.Connected(7415), sample: new Sample(Icons: true)),
        ["7-needs-you"] = () => Home(LinkState.Connected(7415), "Needs You"),
        ["7b-needs-you-choices"] = () => Home(LinkState.Connected(7415), "Needs You", sample: new Sample(Offers: true)),
        ["7d-needs-you-refused"] = () => PhoneQuestionFixtures.Refused(Home(LinkState.Connected(7415), "Needs You", sample: new Sample(Offers: true)), "That question has changed. Read it again, then answer."),
        ["7e-needs-you-changed"] = () => PhoneQuestionFixtures.Changed(Home(LinkState.Connected(7415), "Needs You", sample: new Sample(Offers: true))),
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
        ["11-remove"] = () => Remove(problem: null),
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

    private static NoticesViewModel Notices(bool refused)
    {
        var page = new NoticesViewModel(Wait, Skip, Skip);
        NoticeRow[] rows =
        [
            new("studio-mac", "Tells this phone when a question waits", IsOn: true, Nothing()),
            new("work laptop", "Turned on at the next connect", IsOn: true, Nothing()),
            new("build-box", "Its Sindri is too old for notifications. Update Sindri on it.", IsOn: false, Nothing()),
        ];
        page.Show(refused, rows, canTryAgain: true);
        return page;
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
        var home = Home(LinkState.Connected(7415), sample: new Sample(Replies: replies));
        var boards = (BoardsViewModel)home.Pages[0].Model;
        boards.Panes.Pick(card);
        if (boards.Panes.Beside is [PhoneBoardCard { Talk: { } talk }])
        {
            then?.Invoke(talk);
        }

        return home;
    }

    // What the made-up computer answers.
    private sealed record Sample(bool Empty = false, bool Offers = false, string Replies = "{}", bool Older = false, string Mate = "talk", string Lanes = "not-set-up", bool Icons = false);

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
        var api = new SindriApiClient(new HttpClient(new Canned(sample.Empty, sample.Offers, sample.Replies, sample.Lanes, sample.Icons)), new NoToken(), TimeProvider.System);
#pragma warning restore CA2000
        var context = new PhoneTabContext(_studio, api, static () => new Uri("http://127.0.0.1:7415"), new YesOwner(), null!, TimeProvider.System, static _ => { });   // why: a fixture answers nothing, so no secret is read; its owner check says yes to every question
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

    private static HomeViewModel StillAway()
    {
        var home = Home(LinkState.Failed(LinkFailure.ConnectionRefused));
        home.Follow(LinkState.Reconnecting(6, detail: null, LinkFailure.ConnectionRefused));
        return home;
    }

    // The tabs that would reach the computer draw made-up data instead.
#pragma warning disable CA2000 // why: a fixture lives as long as the screen that shows it
    private static IPhoneTab? SampleTab(string label, PhoneTabContext context, Sample sample) => label switch
    {
        "Wall" => PhoneTabs.Offer(WallFixtures.Tab(context, sample.Older, sample.Empty), context),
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

    // Sindri's answers to the tabs, with made-up cards like the mockups'.
    private sealed class Canned(bool empty, bool offers, string replies, string lanes, bool icons) : HttpMessageHandler
    {
        private const string AsOf = """{"cursor":1,"ledgerHead":1,"projectedAt":null,"rebuilding":false,"stalled":false}""";
        private const string Row = """{"id":"brd_1","name":"Sprint","columns":["To Do","In Progress","In Review"],"autoMove":false}""";

        private const string LimitedSession = """{"ref":"codex/abc","provider":"codex","providerLabel":"Codex","id":"abc","idKnown":true,"state":"idle","asking":null,"stateSource":"hook","estimated":false,"repo":"shop","worktree":null,"host":{"kind":"tmux","label":"tmux","socketKind":null,"attachedClients":0,"terminal":null,"session":null,"pane":null,"socket":null},"lane":null,"launchId":null,"startedAt":null,"since":"2026-01-01T00:00:00Z","focus":{"method":"none","possible":false,"why":null},"title":"Retry the order export","pid":null,"limitedSince":"2026-01-01T00:00:00Z"}""";

        private static string SessionList(string rows) => $$$"""{"sessions":[{{{rows}}}],"recentlyEnded":[],"problems":[],"counts":{"live":1,"asking":0,"outsideWorkflow":0},"empty":null,"asOf":"2026-01-01T00:00:00Z"}""";

        private const string LimitedRow = """{"id":"lane:limited:api","version":1,"kind":"agent-limited","group":"needs-you","title":"api: stopped at its weekly limit","resetsAt":"2099-12-23T17:00:00Z","facts":[],"waitsOn":"you","since":"2026-01-01T00:00:00Z","rank":{"blocks":0,"weight":1,"sinceRank":1,"position":1},"blocksList":[],"links":[],"state":"open","snoozeUntil":null,"doneAt":null,"actions":["open-session"],"source":{"name":"lanes","readAt":"2026-01-01T00:00:00Z","connection":null}}""";

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(request.RequestUri?.AbsolutePath.EndsWith("/reply", StringComparison.Ordinal) == true ? HttpStatusCode.BadRequest : HttpStatusCode.OK) { Content = new StringContent(Answer(request.RequestUri?.AbsolutePath ?? string.Empty), Encoding.UTF8, "application/json") });

        private string Answer(string path) => (empty, path) switch
        {
            (true, "/sindri/boards/brd_1") => $$$"""{"boards":null,"board":{"board":{{{Row}}},"cards":[],"prOnly":[],"leftBehind":0}}""",
            (true, "/sindri/needs-you") => $$$"""{"rows":[],"empty":null,"asOf":{{{AsOf}}}}""",
            (true, "/sindri/decisions") => $$$"""{"decisions":[],"empty":null,"asOf":{{{AsOf}}}}""",
            (true, "/sindri/sessions") => SessionList(string.Empty),
            (true, "/sindri/usage-limits") => """{"providers":[{"provider":"codex","state":"missing","observedAt":null,"windows":[]}]}""",
            (true, "/sindri/home") => $$$"""{"asOf":{{{AsOf}}},"counts":{"needsYou":0,"moving":0,"snoozed":0,"done":0},"needsYou":[],"moving":[],"cursor":null,"degraded":[],"sources":[{"name":"home-lanes","state":"{{{lanes}}}","lastGoodRead":null,"reason":"{{{(string.Equals(lanes, "not-set-up", StringComparison.Ordinal) ? "aw-meta has no team on this box" : "not read yet since Sindri started")}}}"}]}""",
            (_, "/sindri/boards/cards/card_1/reply") => PhoneCardFixtures.Refusal,
            (_, "/sindri/agents/wake/cancel") => PhoneCardFixtures.Cancelled,
            (_, "/sindri/agents/wake") => PhoneSeatFixtures.Woke,
            (_, "/sindri/sessions") when replies.Contains("snd-L7", StringComparison.Ordinal) => PhoneSeatFixtures.Listed,
            _ when path.StartsWith("/sindri/board-cards/", StringComparison.Ordinal) => replies,
            // a wide emoji, two letters, a board without an icon, and two boards of one long name that their repos tell apart
            (_, "/sindri/boards") when icons => """{"boards":[{"id":"brd_1","name":"Sprint","icon":"\ud83d\ude80"},{"id":"brd_2","name":"Payments and billing follow-ups","repo":"acme-platform-engineering/payments-and-billing-service","icon":"QA"},{"id":"brd_3","name":"Payments and billing follow-ups","repo":"acme/shop"}]}""",
            (_, "/sindri/needs-you") when offers => PhoneQuestionFixtures.Offers(AsOf),
            _ => Body(path),
        };

        private static string Card(string id, string title, string key, string pr, string ci) =>
            $$$"""{"card":{"id":"{{{id}}}","column":"In Progress","title":"{{{title}}}","issueKey":"{{{key}}}","version":1},{{{PhoneCardFixtures.RunOf(id)}}}"pr":{"pr":"{{{pr}}}","title":"x","author":null,"url":null,"draft":false,"review":null,"ci":"{{{ci}}}","radar":{{{(string.Equals(id, "card_1", StringComparison.Ordinal) ? "\"ready_merge\"" : "null")}}},"conflict":null,"updatedAt":"2026-01-01T00:00:00Z"}}""";

        private static string Body(string path) => path switch
        {
            "/sindri/usage-limits" => PhoneCardFixtures.Limits(TimeProvider.System.GetUtcNow()),
            "/sindri/sessions" => SessionList(LimitedSession),
            "/sindri/boards" => $$$"""{"boards":[{{{Row}}}]}""",
            "/sindri/boards/brd_1" => $$$"""{"boards":null,"board":{"board":{{{Row}}},"cards":[{{{Card("card_1", "Retry the order export when the bucket is slow", "AW-412", "acme/shop#88", "pass")}}},{{{Card("card_2", "Dark mode for the settings page", "AW-398", "acme/shop#85", "fail")}}},{{{PhoneCardFixtures.LongCard}}},{{{PhoneCardFixtures.LongestTitle}}}],"prOnly":[],"leftBehind":1}}""",
            "/sindri/home" => $$$"""{"asOf":{{{AsOf}}},"counts":{"needsYou":1,"moving":0,"snoozed":0,"done":0},"needsYou":[{{{LimitedRow}}}],"moving":[],"cursor":null,"degraded":[],"sources":[{"name":"home-lanes","state":"ok","lastGoodRead":"2026-01-01T00:00:00Z"}]}""",
            "/sindri/needs-you" => $$$"""{"rows":[{"id":"decision:DEC-1","kind":"decision","label":"decision","subject":{"kind":"decision","id":"DEC-1"},"item":null,"title":"Approve push to main?","reason":"asked by a session in acme/shop","repo":"shop","urgency":"pulse","since":"2026-01-01T00:00:00Z","recordedOnly":false,"notice":null,"answerKind":null,"primaryAction":"Decide","actions":["Decide"],"cli":"x","highRisk":true}],"empty":null,"asOf":{{{AsOf}}}}""",
            "/sindri/decisions" => $$$"""{"decisions":[{"id":"DEC-1","kind":"accept-request","class":"decision","label":"decision","item":null,"itemVersion":0,"repo":"shop","question":"The fix is committed and the checks pass. Push it?","options":[{"id":"accept","label":"Approve","rejectLike":false,"cli":"x"},{"id":"decline","label":"Decline","rejectLike":true,"cli":"y"}],"recommended":"accept","state":"pending","filedBy":"session:cli","filedAt":"2026-01-01T00:00:00Z","recordedOnly":false,"notice":null,"actions":["Decide"],"cli":"x"}],"empty":null,"asOf":{{{AsOf}}}}""",
            _ => "{}",
        };
    }

    private static RemoveComputerViewModel Remove(string? problem, bool elsewhere = false)
    {
        var told = problem is null || elsewhere ? problem : PhoneLabels.KeyNotConfirmed(_studio, problem);
        var view = new RemoveComputerViewModel(_studio, hasKey: true, _ => Task.FromResult(told), static () => Task.FromResult<string?>(null), Wait);
        if (told is not null)
        {
            view.Remove.Execute(parameter: null);
        }

        return view;
    }

    private static FailureViewModel Told(FailureCard card) => new("studio-mac", card, static _ => Task.CompletedTask, Skip);

    private static FailureViewModel Failure(LinkFailure failure, bool asksForLocalNetwork = false, PasswordTrace sent = PasswordTrace.None) =>
        new("studio-mac", FailureText.For(failure, _studio, detail: null, asksForLocalNetwork, sent), static _ => Task.CompletedTask, Skip);

    private sealed class NoClipboard : IClipboard
    {
        public Task<bool> SetText(string text, CancellationToken cancellationToken) => Task.FromResult(true);
    }
}
