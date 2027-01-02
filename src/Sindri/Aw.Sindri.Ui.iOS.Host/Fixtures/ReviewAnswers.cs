using System.Globalization;
using System.Net;
using System.Text;

#pragma warning disable MA0136 // why: JSON reads the same with any line end
namespace Aw.Sindri.Ui.iOS.Host.Fixtures;

/// <summary>Sindri's answers about made-up pull requests.</summary>
internal sealed class ReviewAnswers(ReviewAnswers.State state) : HttpMessageHandler
{
    internal enum State
    {
        Full,
        Empty,
        NoLogin,
        Moved,
        Older,
    }

    private const string Sha = "a1b2c3d4e5f60718293a4b5c6d7e8f9001122334";
    private const string Library = """{"state":"ready","docs":41,"withErrors":0,"unreadableRoots":0,"text":"41 docs"}""";
    private const string Fresh = """[{"source":"github","state":"ok","text":"synced 2 min ago","at":"2026-01-01T09:28:00Z"}]""";

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var path = request.RequestUri?.AbsolutePath ?? string.Empty;
        var (status, body) = state == State.Older ? (HttpStatusCode.NotFound, "{}")
            : path.EndsWith("/submit", StringComparison.Ordinal) ? (HttpStatusCode.Conflict, """{"title":"SND-REVIEW-011","status":409,"detail":"the head moved"}""")
            : (HttpStatusCode.OK, Answer(path));
        return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
    }

    private string Answer(string path) => (state, path) switch
    {
        (State.Empty, "/sindri/reviews") => List("\"dana\"", "null", string.Empty, """{"text":"No open PRs","hint":"PRs that ask for your review show here.","teams":""}"""),
        (State.NoLogin, "/sindri/reviews") => List("null", """{"code":"SND-REVIEW-001","text":"Sindri needs your GitHub login to know which PRs wait on you.","suggested":"dana"}""", string.Empty, "null"),
        (_, "/sindri/reviews") => List("\"dana\"", "null", Groups, "null"),
        (_, "/sindri/boards") => """{"boards":[{"id":"brd_1","name":"Shop","columns":["Build"]}]}""",
        (_, "/sindri/boards/brd_1") => """{"boards":null,"board":{"board":{"id":"brd_1","name":"Shop","columns":["Build"]},"cards":[{"card":{"id":"crd_1","column":"Build","title":"Retry the export","primaryPr":"acme/shop#88"}}],"prOnly":[],"leftBehind":0}}""",
        (_, "/sindri/board-cards/crd_1/merge") => $$"""{"pull":"acme/shop#88","head":"{{Sha}}","review":"approved","blocker":null,"checks":"Passing","base":"main","reviewer":"kim"}""",
        _ => Page,
    };

    private static string List(string login, string prompt, string groups, string empty) =>
        $$"""{"login":{{login}},"loginPrompt":{{prompt}},"notice":null,"freshness":{{Fresh}},"stale":null,"library":{{Library}},"waitingCount":{{(groups.Length > 0 ? "2" : "0")}},"groups":[{{groups}}],"empty":{{empty}},"connect":null}""";

    private static string Groups => $$"""
        {"kind":"waiting","title":"Waiting on you","sections":[
          {"by":"project","id":"p1","name":"Order export","rows":[{{Row("acme/shop", 88, "Retry the order export when the bucket is slow", "kim", ("review requested", "pass"))}}]},
          {"by":"repo","id":null,"name":"acme/label-printing-service","rows":[{{Row("acme/label-printing-service", 1204, "Print the customer's own barcode on every label of a split shipment", "lee", ("new commits", "fail"))}}]}]},
        {"kind":"yours","title":"Yours","sections":[{"by":"repo","id":null,"name":"acme/shop","rows":[{{Row("acme/shop", 91, "Count the retries", "dana", (Waits: null, "running"))}}]}]}
        """;

    private static string Row(string repo, int number, string title, string author, (string? Waits, string Ci) now) =>
        $$"""{"repo":"{{repo}}","number":{{Number(number)}},"title":"{{title}}","author":"{{author}}","draft":false,"openedAt":"2026-01-01T04:30:00Z","lastActivity":"2026-01-01T09:00:00Z","waiting":null,"waitingText":{{(now.Waits is null ? "null" : $"\"{now.Waits}\"")}},"newCommits":null,"ci":"{{now.Ci}}","requiredOpen":1,"requiredText":"1 open","claimsDoc":true,"href":"/reviews/{{repo}}/{{Number(number)}}","commentCount":3,"decision":{{(now.Waits is null ? "\"changes\"" : "null")}},"headSha":"{{Sha}}"}""";

    private static string Page => $$"""
        {"pr":{"repo":"acme/shop","number":88,"title":"Retry the order export when the bucket is slow","author":"kim","yours":false,"draft":false,"state":"open","head":{"sha":"{{Sha}}","sha7":"a1b2c3d","branch":"feat/export-retry"},"base":"main","url":"https://github.com/acme/shop/pull/88","issues":[],"postsFixThreads":true},
        "settings":{"name":"shop","from":"profile"},"moving":null,"offline":null,
        "strip":[{"panel":"requiredChecks","text":"1 of 3 checks open"},{"panel":"ci","text":"CI passing"},{"panel":"conversation","text":"1 open thread"}],
        "panels":[
          {"id":"requiredChecks","state":"ready","text":null,"data":{"checks":[{"id":"c1","title":"The export tests ran","need":"run","status":"pass","detail":"export-tests: success on a1b2c3d","fixTask":false},{"id":"c2","title":"A migration names its rollback","need":"claim","status":"fail","detail":"no rollback in the description","fixTask":true}]} },
          {"id":"docMap","state":"ready","text":null,"data":{"claims":[{"ref":"export#REQ-2","state":"ok","error":null}],"doc":{"id":"export","title":"Order export","path":"docs/export.md","items":[{"id":"REQ-2","title":"A slow bucket never loses an order","kind":"requirement","claimedHere":true,"claimedBy":[],"unclaimed":false,"fixTask":false,"items":[]},{"id":"REQ-3","title":"The shop hears of a failed export","kind":"requirement","claimedHere":false,"claimedBy":[],"unclaimed":true,"fixTask":true,"items":[]}]} } },
          {"id":"testPlan","state":"ready","text":null,"data":{"rows":[{"id":"T1","text":"Export with the bucket held for 30 seconds","verifies":["REQ-2"],"ticked":true}]} },
          {"id":"ci","state":"ready","text":null,"data":{"runs":[{"name":"export-tests","app":"actions","status":"completed","conclusion":"success","sha7":"a1b2c3d","url":"https://github.com/acme/shop/actions/runs/1"}]} },
          {"id":"evidence","state":"empty","text":"No evidence yet","data":{} },
          {"id":"risk","state":"ready","text":null,"data":{"hits":[{"path":"db/migrations/0042_export_attempts.sql","why":"migration","source":"shop"}]} },
          {"id":"conversation","state":"ready","text":null,"data":{"threads":[{"id":"t1","path":"src/Export/Retry.cs","line":12,"resolved":false,"outdated":false,"comments":[{"author":"lee","body":"Does this wait on the UI thread?","at":"2026-01-01T08:00:00Z"},{"author":"kim","body":"No, the worker owns it.","at":"2026-01-01T08:10:00Z"}]}]} }],
        "diff":{"state":"ready","text":null,"fileCount":4,"capped":false,"groups":[
          {"name":"Core","folded":false,"files":[{{File("src/Export/Retry.cs", "modified", 5, 2, Patch)}},{{File("db/migrations/0042_export_attempts.sql", "added", 3, 0, "@@ -0,0 +1,3 @@\\n+ALTER TABLE exports\\n+  ADD COLUMN attempts integer NOT NULL DEFAULT 0;\\n+-- rollback: ALTER TABLE exports DROP COLUMN attempts;")}},{{File("docs/export-flow.png", "modified", 0, 0, patch: null)}}]},
          {"name":"Lockfiles","folded":true,"files":[{{File("package-lock.json", "modified", 12, 12, "@@ -1,1 +1,1 @@\\n-old\\n+new")}}]}]},
        "guide":{"source":"jev","model":"Sonnet","sections":[
          {"key":"mustReview","title":"Must review","priority":"high","summary":"The wait between two tries, and the migration that counts them.","folded":false,"paths":["src/Export/Retry.cs","db/migrations/0042_export_attempts.sql"],"risks":["A migration runs on a table with 2 million rows."]},
          {"key":"skim","title":"Skim","priority":"low","summary":"A lockfile and a picture.","folded":true,"paths":["package-lock.json"],"risks":[]}]} }
        """;

    private const string Patch = """@@ -8,7 +8,10 @@ internal sealed class Retry\n     private readonly IBucket _bucket;\n \n-    internal Task Send(Order order) => _bucket.Put(order);\n-\n+    internal async Task Send(Order order, CancellationToken cancellationToken)\n+    {\n+        await _policy.ExecuteAsync(token => _bucket.Put(order, token), cancellationToken).ConfigureAwait(false);\n+        _log.ExportSent(order.Id);\n+    }\n \n     internal const int Attempts = 3;""";

    private static string File(string path, string status, int added, int removed, string? patch) =>
        $$"""{"path":"{{path}}","status":"{{status}}","previousPath":null,"similarity":null,"additions":{{Number(added)}},"deletions":{{Number(removed)}},"patch":{{(patch is null ? "null" : $"\"{patch}\"")}},"omitted":null,"note":null,"url":"https://github.com/acme/shop/pull/88/files"}""";

    private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);
}
