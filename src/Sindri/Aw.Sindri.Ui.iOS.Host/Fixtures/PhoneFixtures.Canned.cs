using System.Net;
using System.Text;

namespace Aw.Sindri.Ui.iOS.Host.Fixtures;

/// <content>What the made-up computer of the sample screens answers.</content>
internal static partial class PhoneFixtures
{
    // Sindri's answers to the tabs, with made-up cards like the mockups'.
    private sealed class Canned(bool empty, bool offers, string replies, string lanes, bool icons, bool unread) : HttpMessageHandler
    {
        private const string AsOf = """{"cursor":1,"ledgerHead":1,"projectedAt":null,"rebuilding":false,"stalled":false}""";
        private const string Row = """{"id":"brd_1","name":"Sprint","columns":["To Do","In Progress","In Review"],"autoMove":false}""";

        private const string LimitedSession = """{"ref":"codex/abc","provider":"codex","providerLabel":"Codex","id":"abc","idKnown":true,"state":"idle","asking":null,"stateSource":"hook","estimated":false,"repo":"shop","worktree":null,"host":{"kind":"tmux","label":"tmux","socketKind":null,"attachedClients":0,"terminal":null,"session":null,"pane":null,"socket":null},"lane":null,"launchId":null,"startedAt":null,"since":"2026-01-01T00:00:00Z","focus":{"method":"none","possible":false,"why":null},"title":"Retry the order export","pid":null,"limitedSince":"2026-01-01T00:00:00Z"}""";

        private static string SessionList(string rows) => $$$"""{"sessions":[{{{rows}}}],"recentlyEnded":[],"problems":[],"counts":{"live":1,"asking":0,"outsideWorkflow":0},"empty":null,"asOf":"2026-01-01T00:00:00Z"}""";

        private const string LimitedRow = """{"id":"lane:limited:api","version":1,"kind":"agent-limited","group":"needs-you","title":"api: stopped at its weekly limit","resetsAt":"2099-12-23T17:00:00Z","facts":[],"waitsOn":"you","since":"2026-01-01T00:00:00Z","rank":{"blocks":0,"weight":1,"sinceRank":1,"position":1},"blocksList":[],"links":[],"state":"open","snoozeUntil":null,"doneAt":null,"actions":["open-session"],"source":{"name":"lanes","readAt":"2026-01-01T00:00:00Z","connection":null}}""";

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri?.AbsolutePath ?? string.Empty;
            var failed = unread && string.Equals(path, "/sindri/needs-you", StringComparison.Ordinal);
            var status = failed || path.EndsWith("/reply", StringComparison.Ordinal) ? HttpStatusCode.BadRequest : HttpStatusCode.OK;
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(failed ? Unread : Answer(path), Encoding.UTF8, "application/json") });
        }

        private const string Unread = """{"type":"about:blank","title":"SND-CLI-001","status":400,"detail":"the computer did not answer in time"}""";

        // the first card's issue has subtasks and is one itself
        public bool Family { get; init; }

        // cards with every wording of a priority and a due date, against the day of a clock that stands still
        public bool Details { get; init; }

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
            _ => Shown(path),
        };

        private string Shown(string path) => PhoneCardFixtures.Saved(Body(path), Family, Details);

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
}
