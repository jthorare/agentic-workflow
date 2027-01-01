using System.Globalization;
using System.Net;
using System.Text;

namespace Aw.Sindri.Ui.iOS.Host.Fixtures;

/// <summary>What Sindri answers the made-up Projects tab.</summary>
/// <param name="state">What it knows.</param>
internal sealed class ProjectAnswers(ProjectAnswers.State state) : HttpMessageHandler
{
    internal enum State
    {
        Full,
        Empty,
        Older,
    }

    private const string Freshness = """[{"source":"linear-projects","state":"ok","text":"synced 2 min ago","at":"2026-01-01T09:28:00Z"}]""";
    private const string OnCall = """{"enabled":false,"configured":true,"assigneeId":"u1","assigneeName":"Dana","bugLabelId":"l1","workflowSlug":"bug-to-pr","destinationSummary":"acme/shop","lastBaselineAt":null}""";
    private const string Feed = """{"state":"ok","lastSyncedAt":"2026-01-01T09:28:00Z","code":null,"reread":null}""";

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var path = request.RequestUri?.AbsolutePath ?? string.Empty;
        var (status, body) = state == State.Older ? (HttpStatusCode.NotFound, "{}")
            : path.EndsWith("/change", StringComparison.Ordinal) ? (HttpStatusCode.Conflict, """{"title":"SND-PROJECT-409","status":409,"detail":"the project changed since"}""")
            : (HttpStatusCode.OK, Answer(path));
        return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
    }

    private string Answer(string path) => (state, path) switch
    {
        (State.Empty, "/sindri/projects") => """{"empty":null,"viewer":null,"freshness":[],"projects":[],"finished":[],"hidden":[]}""",
        (State.Empty, "/sindri/linear/triage") => $$"""{"connected":false,"viewer":null,"writeEnabled":false,"feed":{{Feed}},"onCall":{{OnCall}},"items":[],"snoozedCount":0}""",
        (_, "/sindri/projects") => $$"""{"empty":null,"viewer":"Dana","freshness":{{Freshness}},"projects":[{{Export("Ship the retry first.", 7)}},{{DarkMode}},{{Billing}}],"finished":[{{Done}}],"hidden":[{{Spike}}]}""",
        (_, "/sindri/projects/linear") => """{"error":null,"projects":[{"key":"linear:project/7","name":"Warehouse label printing","lead":"Kim","state":"planned","openIssues":9,"url":null},{"key":"linear:project/8","name":"Search that forgives typos in every language the shop sells in","lead":null,"state":"inProgress","openIssues":31,"url":null}]}""",
        (_, "/sindri/linear/triage") => $$"""{"connected":true,"viewer":{"id":"u1","name":"Dana"},"writeEnabled":true,"feed":{{Feed}},"onCall":{{OnCall}},"items":[{{Issue("AW-501", "Checkout shows yesterday's price after midnight", 1, "bug")}},{{Issue("AW-498", "Export the order list as a spreadsheet with the customer's own column names", 3, "request")}}],"snoozedCount":2}""",
        _ => $$"""{"viewer":"Dana","freshness":{{Freshness}},"project":{{Export("Kim raised the bucket limits. Nothing to wait for.", 8)}},"hidden":false,"updates":[]}""",
    };

    private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);

    private static string Issue(string key, string title, int priority, string label) =>
        $$"""{"key":"{{key}}","record":"linear:issue/{{key}}","url":null,"title":"{{title}}","team":{"id":"t1","key":"AW"},"state":{"id":"s1","name":"Triage","type":"triage"},"priority":{{Number(priority)}},"assignee":null,"project":null,"cycle":null,"labels":[{"id":"l1","name":"{{label}}","color":null}],"updatedAt":"2026-01-01T07:30:00Z","link":null,"pr":null}""";

    private static string Export(string notes, int version) =>
        Card("linear:project/1", "led", "Order export that survives a slow bucket", version, string.Concat(
        $$""" "state":"inProgress","health":"atRisk","lead":{"you":true,"name":null},"target":"2026-01-16","openIssues":6,"notes":"{{notes}}",""",
        """ "links":[{"label":"Linear project","url":"https://linear.app/acme/project/export"},{"label":"Design note","url":"https://docs.acme.example/export"}],""",
        """ "branches":[{"repo":"acme/shop","name":"feat/export-","prefix":true}],"items":["ITM-0123456789abcdef0123456789abcdef"],""",
        """ "truth":{"openPrs":[""",
        """{"url":"https://github.com/acme/shop/pull/88","repo":"acme/shop","number":88,"title":"Retry the order export when the bucket is slow","state":"waiting","decidedAt":null,"waitingOn":"dana","waitsOnYou":true},""",
        """{"url":"https://github.com/acme/shop/pull/91","repo":"acme/shop","number":91,"title":"Count the retries","state":"ciRed","decidedAt":null,"waitingOn":null,"waitsOnYou":false}],""",
        """ "openItems":5,"doneItems":3,"totalItems":8,"runningAgents":2,"health":{"level":"atRisk","reason":"At risk: 1 of 2 PRs red","blocked":1},"blockedOnYou":true}"""));

    private static string DarkMode => Card("prj_2", "attached", "Dark mode for the settings page", 2, """
        "state":"planned","health":"onTrack","lead":{"you":false,"name":"Kim"},"target":"2026-02-20","openIssues":4,"notes":null,"links":[],"branches":null,"items":null,"truth":null
        """);

    private static string Billing => Card("prj_3", "handMade", "Billing reports", 1, """
        "state":"inProgress","health":null,"lead":null,"target":null,"openIssues":null,"notes":null,"links":[],"branches":null,"items":null,"truth":null
        """);

    private static string Done => Card("prj_4", "handMade", "Faster product search", 4, """
        "state":"done","health":null,"lead":{"you":true,"name":null},"target":null,"openIssues":null,"notes":null,"links":[],"branches":null,"items":null,"truth":null
        """);

    private static string Spike => Card("linear:project/5", "led", "Voice ordering spike", 1, """
        "state":"paused","health":"offTrack","lead":{"you":true,"name":null},"target":null,"openIssues":2,"notes":null,"links":[],"branches":null,"items":null,"truth":null
        """);

    private static string Card(string id, string origin, string name, int version, string rest) =>
        $$"""{"id":"{{id}}","origin":"{{origin}}","name":"{{name}}","description":null,"stateSetByOwner":false,"counting":false,"openPrs":null,"prScope":null,"lastActivity":"2026-01-01T08:00:00Z","finishedAt":null,"repos":[],"synced":true,"version":{{Number(version)}},{{rest}}}""";
}
