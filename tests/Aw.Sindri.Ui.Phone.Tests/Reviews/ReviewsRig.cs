using System.Globalization;
using System.Net;
using Aw.RemoteLink.Core;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Phone.Reviews;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Platform;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Phone.Tests.Reviews;

/// <summary>The Reviews tab over made-up answers, with the doors to the other tabs written down.</summary>
internal sealed class ReviewsRig
{
    internal const string List = "GET /sindri/reviews";
    internal const string One = "GET /sindri/reviews/acme/shop/1";
    internal const string Two = "GET /sindri/reviews/acme/shop/2";
    internal const string Submit = "POST /sindri/reviews/acme/shop/1/submit";
    internal const string Comment = "POST /sindri/reviews/acme/shop/1/comment";
    internal const string Fix = "POST /sindri/reviews/acme/shop/1/fix";
    internal const string Merge = "POST /sindri/board-cards/merge";
    internal const string Patch = "@@ -1,2 +1,2 @@\\n keep\\n-old\\n+new";

    internal static readonly string Old = new('a', 40);
    internal static readonly string New = new('b', 40);

    internal ReviewsRig(string? folder = null)
    {
        var studio = new Computer(ComputerId.Create("studio").Value, "Studio", "studio.local", "dev");
        var api = new SindriApiClient(new HttpClient(Sindri), new Token(), TimeProvider.System);
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 1, 1, 9, 0, 0, TimeSpan.Zero));
        Context = new(studio, api, static () => new Uri("http://127.0.0.1:7415"), Owner, null!, clock, static _ => { })
        {
            ChatFolder = folder,
            StartRequested = (repo, prompt) => Went.Add($"start {repo} {prompt}"),
            MateRequested = request => Went.Add($"mate {request.Prompt}"),
            Select = tab => Went.Add($"tab {tab}"),
        };
        Tab = new ReviewsViewModel(Context);
        Context.ReviewRequested = Tab.OpenPr;
        Sindri.On(List, ListOf([Row("acme/shop", 1), Row("acme/shop", 2)]));
        Sindri.On(One, PageOf(1, Old));
        Sindri.On(Two, PageOf(2, Old));
    }

    internal CannedSindri Sindri { get; } = new();

    internal FakeAppLock Owner { get; } = new() { Name = "Touch ID" };

    internal List<string> Went { get; } = [];

    internal PhoneTabContext Context { get; }

    internal ReviewsViewModel Tab { get; }

    internal PhoneReviewDetailViewModel Pull => Assert.IsType<PhoneReviewDetailViewModel>(Tab.Panes.Picked);

    internal int Count(string route) => Sindri.Calls.Count(c => string.Equals(c, route, StringComparison.Ordinal));

    internal async Task<PhoneReviewDetailViewModel> Open(int number = 1)
    {
        await Tab.Load();
        Tab.Panes.Pick(ReviewWords.Ref("acme/shop", number));
        await Pull.Reload.Run();
        return Pull;
    }

    internal async Task<ReviewSubmitSheetViewModel> Write(ReviewVerdict verdict, string body)
    {
        await (await Open()).Review.Run();
        var sheet = Assert.IsType<ReviewSubmitSheetViewModel>(Tab.Sheet);
        sheet.Choose(verdict);
        sheet.Body = body;
        return sheet;
    }

    internal void Refuse(string route, string code, HttpStatusCode status = HttpStatusCode.Conflict) =>
        Sindri.On(route, $$"""{"title":"{{code}}","status":{{Number((int)status)}},"detail":"no"}""", status);

    internal static string ListOf(string[] waiting, string[]? yours = null, string prompt = "null", string empty = "null") =>
        $$"""{"login":"dana","loginPrompt":{{prompt}},"notice":null,"freshness":[],"stale":null,"library":{"state":"ready","docs":0,"withErrors":0,"unreadableRoots":0,"text":""},"waitingCount":{{Number(waiting.Length)}},"groups":[{{Group("waiting", waiting)}},{{Group("yours", yours ?? [])}}],"empty":{{empty}},"connect":null}""";

    private static string Group(string kind, string[] rows) => $$"""{"kind":"{{kind}}","title":"{{kind}}","sections":[{"by":"repo","id":null,"name":"acme","rows":[{{string.Join(',', rows)}}]}]}""";

    internal static string Row(string repo, int number, string? head = null, string ci = "pass") =>
        $$"""{"repo":"{{repo}}","number":{{Number(number)}},"title":"Change {{Number(number)}}","author":"kim","draft":false,"openedAt":"2026-01-01T04:00:00Z","lastActivity":"2026-01-01T08:00:00Z","waiting":null,"waitingText":"review requested","newCommits":null,"ci":"{{ci}}","requiredOpen":0,"requiredText":null,"claimsDoc":false,"href":"x","headSha":"{{head ?? Old}}"}""";

    internal static string PageOf(int number, string head, string? patch = Patch, bool isYours = false, bool isCached = false, string guide = "null") =>
        $$"""{"pr":{"repo":"acme/shop","number":{{Number(number)}},"title":"Change {{Number(number)}}","author":"kim","yours":{{(isYours ? "true" : "false")}},"draft":false,"state":"open","head":{"sha":"{{head}}","sha7":"{{head[..7]}}","branch":"feat"},"base":"main","url":"https://github.com/acme/shop/pull/1","issues":[]},"settings":null,"moving":null,"offline":{{(isCached ? """{"cachedAt":"2026-01-01T08:00:00Z","text":"as of 08:00"}""" : "null")}},"strip":[],"panels":[{"id":"requiredChecks","state":"ready","text":null,"data":{"checks":[{"id":"c1","title":"Tests ran","need":"run","status":"fail","detail":"red","fixTask":true}]} },{"id":"evidence","state":"empty","text":null,"data":{} }],"diff":{"state":"ready","text":null,"fileCount":2,"capped":false,"groups":[{"name":"Core","folded":false,"files":[{{File("src/a.cs", patch)}},{{File("logo.png", patch: null)}}]},{"name":"Locks","folded":true,"files":[{{File("lock.json", Patch)}}]}]},"guide":{{guide}}}""";

    internal static string Lines(int count) => $"@@ -0,0 +1,{Number(count)} @@" + string.Concat(Enumerable.Range(1, count).Select(static i => "\\n+line " + Number(i)));

    private static string File(string path, string? patch) =>
        $$"""{"path":"{{path}}","status":"modified","previousPath":null,"similarity":null,"additions":1,"deletions":1,"patch":{{(patch is null ? "null" : $"\"{patch}\"")}},"omitted":null,"note":null,"url":"x"}""";

    private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);

    private sealed class Token : IHumanTokenSource
    {
        public string Location => "memory";

        public ValueTask<string?> Read(CancellationToken cancellationToken) => new("t");
    }
}
