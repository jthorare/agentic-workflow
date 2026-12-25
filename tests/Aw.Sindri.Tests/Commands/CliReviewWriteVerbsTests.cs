using System.Net;
using System.Text.Json;
using Aw.Kernel;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Features.RunReviewAction;
using Aw.Sindri.Features.SendReviewFix;
using Aw.Sindri.Host.Commands;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Commands;

/// <summary>'sindri review fix' and 'sindri review action' (#4859): thin clients of their routes; owner-only rules stay on the route.</summary>
public sealed class CliReviewWriteVerbsTests : IDisposable
{
    private const string Head = "0123456789abcdef0123456789abcdef01234567";
    private const string PullUrl = "https://github.com/acme/widgets/pull/7";
    private static readonly FakeControlPlaneProbe _probe = FakeControlPlaneProbe.For(new ControlEndpoint(new Uri("http://127.0.0.1:7410"), 42, 3), new Ping(42, 3));
    private static readonly SendReviewFixResponse _fixAnswer = new(ItemId.From("ITM-01J00000000000000000000001"), Posted: true, PostCode: null, PostError: null, "babysitter", Session: null, FileError: null);
    private readonly StringWriter _out = new();
    private readonly StringWriter _error = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        _out.Dispose();
        _error.Dispose();
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Fix_posts_to_the_pr_fix_route_and_prints_the_item_and_route()
    {
        var api = new RoutedApi().OnPost("/sindri/reviews/acme/widgets/7/fix", HttpStatusCode.OK, _fixAnswer);
        var launches = new List<bool>();

        var code = await Verbs(api, launches).Fix(["acme/widgets#7", "Guard the null.", "--head", Head, "--file", "src/a.cs", "--line", "42", "--side", "new"], Token);

        Assert.Equal(0, code);
        Assert.Equal("ITM-01J00000000000000000000001 sent: thread posted, babysitter\n", _out.ToString().ReplaceLineEndings("\n"));
        var call = Assert.Single(api.Calls);
        Assert.Equal(("POST", "/sindri/reviews/acme/widgets/7/fix"), (call.Method, call.Path));
        using var body = JsonDocument.Parse(call.Body!);
        Assert.Equal(("line", "Guard the null.", Head, "src/a.cs", 42, "new"), (
            body.RootElement.GetProperty("kind").GetString(),
            body.RootElement.GetProperty("text").GetString(),
            body.RootElement.GetProperty("head").GetString(),
            body.RootElement.GetProperty("path").GetString(),
            body.RootElement.GetProperty("line").GetInt32(),
            body.RootElement.GetProperty("side").GetString()));
        Assert.Equal([true], launches);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Fix_accepts_a_pull_url_supports_json_and_respects_no_start()
    {
        var api = new RoutedApi().OnPost("/sindri/reviews/acme/widgets/7/fix", HttpStatusCode.OK, _fixAnswer);
        var launches = new List<bool>();

        var code = await Verbs(api, launches).Fix([PullUrl, "CI is red.", "--head", Head, "--source", "ci", "--json", "--no-start"], Token);

        Assert.Equal(0, code);
        Assert.Contains("\"went\":\"babysitter\"", _out.ToString(), StringComparison.Ordinal);
        var call = Assert.Single(api.Calls);
        using var body = JsonDocument.Parse(call.Body!);
        Assert.Equal(("check", "ci"), (body.RootElement.GetProperty("kind").GetString(), body.RootElement.GetProperty("sourceId").GetString()));
        Assert.Equal([false], launches);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Fix_reports_route_refusals_and_bad_arguments()
    {
        var api = new RoutedApi().OnPostRaw("/sindri/reviews/acme/widgets/7/fix", HttpStatusCode.Forbidden, """{"type":"about:blank","title":"SND-AUTH-002","status":403,"detail":"sending a fix task needs a caller"}""");

        Assert.Equal(2, await Verbs(api).Fix(["acme/widgets#7", "Guard the null."], Token));
        Assert.Equal(2, await Verbs(api).Fix(["not-a-pr", "Guard the null.", "--head", Head], Token));
        Assert.Equal(2, await Verbs(api).Fix(["acme/widgets#7", "Guard the null.", "--head", Head, "--line", "abc"], Token));
        Assert.Equal(2, await Verbs(api).Fix(["acme/widgets#7", "Guard the null.", "--head", Head, "--bogus"], Token));
        Assert.Contains("usage: sindri review fix <pr> <text>", _error.ToString(), StringComparison.Ordinal);

        Assert.Equal(2, await Verbs(api).Fix(["acme/widgets#7", "Guard the null.", "--head", Head], Token));
        Assert.Contains("SND-AUTH-002", _error.ToString(), StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Action_posts_to_the_pr_action_route_and_maps_exit_code()
    {
        var okApi = new RoutedApi().OnPost("/sindri/reviews/acme/widgets/7/action", HttpStatusCode.OK, new RunReviewActionResponse(Ran: true, 0, TimedOut: false, "feat/x\n"));
        var launches = new List<bool>();

        var ok = await Verbs(okApi, launches).Action(["acme/widgets#7", "echo {head}", "--head", "feat/x", "--base", "main"], Token);

        Assert.Equal(0, ok);
        Assert.Equal("exited 0\nfeat/x\n", _out.ToString().ReplaceLineEndings("\n"));
        var call = Assert.Single(okApi.Calls);
        Assert.Equal(("POST", "/sindri/reviews/acme/widgets/7/action"), (call.Method, call.Path));
        using var body = JsonDocument.Parse(call.Body!);
        Assert.Equal(("echo {head}", PullUrl, "feat/x", "main"), (
            body.RootElement.GetProperty("command").GetString(),
            body.RootElement.GetProperty("url").GetString(),
            body.RootElement.GetProperty("head").GetString(),
            body.RootElement.GetProperty("base").GetString()));
        Assert.Equal([true], launches);

        var failedApi = new RoutedApi().OnPost("/sindri/reviews/acme/widgets/7/action", HttpStatusCode.OK, new RunReviewActionResponse(Ran: true, 3, TimedOut: false, "boom"));
        Assert.Equal(1, await Verbs(failedApi).Action([PullUrl, "false", "--head", "feat/x", "--base", "main"], Token));
        Assert.Contains("exited 3\nboom\n", _out.ToString().ReplaceLineEndings("\n"), StringComparison.Ordinal);

        var slowApi = new RoutedApi().OnPost("/sindri/reviews/acme/widgets/7/action", HttpStatusCode.OK, new RunReviewActionResponse(Ran: false, -1, TimedOut: true, string.Empty));
        Assert.Equal(1, await Verbs(slowApi).Action([PullUrl, "sleep 99", "--head", "feat/x", "--base", "main", "--json", "--no-start"], Token));
        Assert.Contains("\"timedOut\":true", _out.ToString(), StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Action_forwards_owner_only_SND_AUTH_002_and_refuses_bad_arguments()
    {
        var api = new RoutedApi().OnPostRaw("/sindri/reviews/acme/widgets/7/action", HttpStatusCode.Forbidden, """{"type":"about:blank","title":"SND-AUTH-002","status":403,"detail":"running a review action is owner-only"}""");

        Assert.Equal(2, await Verbs(api).Action(["acme/widgets#7", "echo hi", "--head", "feat/x"], Token));
        Assert.Equal(2, await Verbs(api).Action(["not-a-pr", "echo hi", "--head", "feat/x", "--base", "main"], Token));
        Assert.Contains("usage: sindri review action <pr> <command>", _error.ToString(), StringComparison.Ordinal);

        Assert.Equal(2, await Verbs(api).Action(["acme/widgets#7", "echo hi", "--head", "feat/x", "--base", "main"], Token));
        Assert.Contains("SND-AUTH-002", _error.ToString(), StringComparison.Ordinal);
    }

    private ReviewWriteVerbs Verbs(RoutedApi api, List<bool>? launches = null)
    {
        var client = new ControlPlaneClient(_probe, SliceHarness.Json,
            CallerHeaders.For(new AgentSession(Terminal: true, Prover: false, Launch: null), InMemoryHumanTokenStore.WithToken(), _ => ValueTask.FromResult((RepoName?)null)), handler: api);
        return new ReviewWriteVerbs(client, new Output(_out, _error, SliceHarness.Json), (launch, _) =>
        {
            launches?.Add(launch);
            return Task.FromResult<Error?>(null);
        });
    }
}
