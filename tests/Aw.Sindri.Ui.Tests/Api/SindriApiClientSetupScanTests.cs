using System.Net;
using System.Text;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Api.Setup;
using Aw.Sindri.Ui.Testing;

namespace Aw.Sindri.Ui.Tests.Api;

/// <summary>The client's streamed repo scan (GET /sindri/setup/repos, first-run spec §3.3): headers, query, NDJSON framing, stale-token retry, and refusals.</summary>
[Lane(TestLane.Unit)]
public sealed class SindriApiClientSetupScanTests
{
    private static readonly Uri _api = new("http://127.0.0.1:7410/");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ScanRepos_sends_human_ui_headers_and_optional_root_and_depth_query()
    {
        var server = new FakeSindriApi
        {
            ScanReposRows = [new RepoScanRowView("/work/app", "github.com", "acme/app", Known: true, InProfile: false, Worktrees: 1)],
            ScanReposEnd = new RepoScanEndView(Done: true, Folders: 9, Repos: 1, KnownFailed: false),
        };
        var handler = new FakeSindriHandler(server);
        var client = new SindriApiClient(new HttpClient(handler), new InMemoryHumanToken("tok-1"), TimeProvider.System);

        var lines = await Collect(client.ScanRepos(_api, "~/work", 4, Token));

        Assert.Equal(2, lines.Count);
        var seen = Assert.Single(handler.Requests);
        Assert.Equal(("GET", "/sindri/setup/repos", "human", "ui", "tok-1", null, null), (seen.Method, seen.Path, seen.Caller, seen.Client, seen.Token, seen.Terminal, seen.Origin));
        Assert.Equal("?root=~%2Fwork&depth=4", seen.Query);
    }

    [Fact]
    public async Task ScanRepos_retries_once_when_the_human_token_is_stale()
    {
        var server = new FakeSindriApi
        {
            ScanReposEnd = new RepoScanEndView(Done: true, Folders: 2, Repos: 0, KnownFailed: false),
        };
        var handler = new FakeSindriHandler(server) { RequiredToken = "fresh-tok" };
        var token = new InMemoryHumanToken();
        token.Then("stale-tok", "fresh-tok");
        var client = new SindriApiClient(new HttpClient(handler), token, TimeProvider.System);

        var lines = await Collect(client.ScanRepos(_api, root: null, depth: null, Token));

        _ = Assert.Single(lines);
        Assert.True(lines[0].IsSuccess);
        Assert.Equal(["stale-tok", "fresh-tok"], handler.Requests.Select(static r => r.Token), StringComparer.Ordinal);
    }

    [Fact]
    public async Task ScanRepos_reports_bad_answer_on_a_corrupt_ndjson_line()
    {
        var client = new SindriApiClient(new HttpClient(new RawHandler(HttpStatusCode.OK, "{not-json\n")), new InMemoryHumanToken("tok-1"), TimeProvider.System);

        var lines = await Collect(client.ScanRepos(_api, root: null, depth: null, Token));

        var only = Assert.Single(lines);
        Assert.True(only.IsError);
        Assert.Equal(SindriUiErrors.BadAnswer.Code, only.Error.Code);
    }

    [Fact]
    public async Task ScanRepos_reads_known_failed_on_the_closing_line()
    {
        var server = new FakeSindriApi
        {
            ScanReposRows = [new RepoScanRowView("/work/app", "github.com", "acme/app", Known: false, InProfile: false, Worktrees: 0)],
            ScanReposEnd = new RepoScanEndView(Done: true, Folders: 5, Repos: 1, KnownFailed: true),
        };
        var client = new SindriApiClient(new HttpClient(new FakeSindriHandler(server)), new InMemoryHumanToken("tok-1"), TimeProvider.System);

        var lines = await Collect(client.ScanRepos(_api, root: null, depth: null, Token));

        Assert.Equal(2, lines.Count);
        Assert.True(lines[1].Value.End?.KnownFailed == true);
    }

    [Fact]
    public async Task ScanRepos_that_the_caller_cancels_ends_as_cancelled_not_as_unreachable()
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var server = new FakeSindriApi
        {
            ScanReposRows = [new RepoScanRowView("/work/app", "github.com", "acme/app", Known: false, InProfile: false, Worktrees: 0)],
            BeforeScanRow = static (_, ct) => Task.Delay(Timeout.InfiniteTimeSpan, ct),
        };
        var client = new SindriApiClient(new HttpClient(new FakeSindriHandler(server)), new InMemoryHumanToken("tok-1"), TimeProvider.System);
        stop.CancelAfter(TimeSpan.FromMilliseconds(100));

        _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Collect(client.ScanRepos(_api, root: null, depth: null, stop.Token)));
    }

    private static async Task<List<Result<RepoScanLineView>>> Collect(IAsyncEnumerable<Result<RepoScanLineView>> stream)
    {
        var list = new List<Result<RepoScanLineView>>();
        await foreach (var item in stream.WithCancellation(Token))
        {
            list.Add(item);
        }

        return list;
    }

    private sealed class RawHandler(HttpStatusCode code, string body) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(code) { Content = new StringContent(body, Encoding.UTF8, "application/x-ndjson") });
    }
}
