using Aw.Sindri.Client;
using Aw.Sindri.Cli.Commands;
using System.Net;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Features.DraftWorkshop;
using Aw.Sindri.Features.GetWorkshop;
using Aw.Sindri.Features.WriteWorkshopDraft;
using Aw.Sindri.Testing;
using Aw.Workshop.Core;
using Aw.Workshop.Core.Learn;

namespace Aw.Sindri.Tests.Commands;

/// <summary>'sindri workshop show|approve' (issue 7047) over a routed API: the checkout it asks for, what it prints and bad usage.</summary>
[Lane(TestLane.Unit)]
public sealed class CliWorkshopVerbsTests : IDisposable
{
    private static readonly FakeControlPlaneProbe _probe = FakeControlPlaneProbe.For(new ControlEndpoint(new Uri("http://127.0.0.1:7410"), 42, 3), new Ping(42, 3));
    private static readonly WorkshopApproval _approval = new("demo", "/work/demo", "abc", DateTimeOffset.UnixEpoch, "human:cli");
    private readonly StringWriter _out = new();
    private readonly StringWriter _error = new();
    private readonly StringWriter _asked = new();
    private string _typed = string.Empty;
    private bool _terminal = true;

    public void Dispose()
    {
        _out.Dispose();
        _error.Dispose();
        _asked.Dispose();
    }

    [Fact]
    public async Task Show_reads_the_current_folder_and_prints_every_part_a_person_approves()
    {
        var api = Steps();

        Assert.Equal(0, await Run(api, "show"));

        Assert.Equal(Printed + "not approved. A person approves exactly these steps and settings files with: sindri workshop approve abc\n", _out.ToString());
        Assert.EndsWith("worktree=%2Fwork%2Fdemo%2Fsrc", api.Calls[^1].Query, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Show_prints_step_env_sorted_with_quoted_values()
    {
        var env = new Dictionary<string, string>(StringComparer.Ordinal) { ["Z_FLAG"] = "it's\nfake", ["API_URL"] = "http://127.0.0.1:${STEP_API_PORT}" };
        var api = new RoutedApi().On("/sindri/workshop", HttpStatusCode.OK, new GetWorkshopResponse("demo", "/work/demo", "abc", Approved: false, Approval: null, Commit: null, Doubt: null,
        [
            new WorkshopStep("web", WorkshopStepKind.Server, ["/bin/bash", "-c", "pnpm web"], Ready: "/", Open: true, Env: env),
        ], []));

        Assert.Equal(0, await Run(api, "show"));

        var shown = _out.ToString();
        var apiIdx = shown.IndexOf("       env       API_URL='http://127.0.0.1:${STEP_API_PORT}'\n", StringComparison.Ordinal);
        var zIdx = shown.IndexOf("       env       Z_FLAG='it'\\''s\\nfake'\n", StringComparison.Ordinal);
        Assert.True(apiIdx >= 0 && zIdx > apiIdx, shown);
    }

    [Fact]
    public async Task Draft_shows_the_hash_and_the_last_route_proof_without_writing()
    {
        var api = Draft();

        Assert.Equal(0, await Run(api, "draft"));

        Assert.Equal("/sindri/workshop/draft", Assert.Single(api.Calls).Path);
        Assert.Contains("route  '/orders'  Stale", _out.ToString(), StringComparison.Ordinal);
        Assert.Contains("sindri workshop draft abc", _out.ToString(), StringComparison.Ordinal);
        Assert.Empty(_asked.ToString());
    }

    [Theory]
    [InlineData("yes", "abc", 0)]
    [InlineData("no", "abc", 2)]
    [InlineData("yes", "old", 2)]
    public async Task Writing_requires_the_displayed_hash_and_an_explicit_yes(string answer, string hash, int exit)
    {
        var api = Draft().OnPost("/sindri/workshop/draft/write", HttpStatusCode.OK, new WriteWorkshopDraftResponse("demo", "/work/demo/workshop.json", "abc"));
        _typed = answer + "\n";

        Assert.Equal(exit, await Run(api, "draft", hash));

        if (exit == 0)
        {
            Assert.Contains("Write exactly this file?", _asked.ToString(), StringComparison.Ordinal);
            Assert.Equal("""{"hash":"abc","repo":"demo","worktree":"/work/demo"}""", api.Calls[^1].Body);
        }
        else
        {
            _ = Assert.Single(api.Calls);
        }
    }

    private static RoutedApi Draft() => new RoutedApi().On("/sindri/workshop/draft", HttpStatusCode.OK, new DraftWorkshopResponse(
        "demo", "/work/demo", "abc", Exists: false, ["package.json"], [], [new WorkshopStep("web", WorkshopStepKind.Server, ["npm", "run", "dev"], Ready: "/")],
        [new LearnedRouteFact("/orders", RouteFactState.Stale, new Dictionary<string, string>(StringComparer.Ordinal) { ["pages/orders.tsx"] = new string('a', 64) })]));

    [Fact]
    public async Task Approve_shows_the_steps_and_sends_the_yes_a_person_types()
    {
        var api = Steps().OnPost("/sindri/workshop/approve", HttpStatusCode.OK, _approval);
        _typed = "yes\n";

        Assert.Equal(0, await Run(api, "approve", "abc", "--worktree", "../other"));

        Assert.Equal(Printed + "Your yes covers these steps and settings files as they are now, not the scripts they start.\nApprove them? Type yes: ", _asked.ToString());
        Assert.Equal("approved for demo\n", _out.ToString().ReplaceLineEndings("\n"));
        Assert.EndsWith("worktree=%2Fwork%2Fdemo%2Fother", api.Calls[0].Query, StringComparison.Ordinal);
        Assert.Equal("""{"hash":"abc","repo":"demo","worktree":"/work/demo","commit":null}""", api.Calls[^1].Body);
    }

    [Fact]
    public async Task Approve_says_when_the_commits_may_come_from_a_fork_and_sends_the_commit_that_was_shown()
    {
        var api = Steps("commit cccccccccc may come from a fork").OnPost("/sindri/workshop/approve", HttpStatusCode.OK, _approval);
        _typed = "yes\n";

        Assert.Equal(0, await Run(api, "approve", "abc"));

        Assert.StartsWith("demo  '/work/demo'\n  look closer: commit cccccccccc may come from a fork.\n  a yes counts for commit " + new string('c', 40) + " in this worktree only\n", _asked.ToString(), StringComparison.Ordinal);
        Assert.EndsWith(",\"commit\":\"" + new string('c', 40) + "\"}", api.Calls[^1].Body, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false, false, false, true)]
    [InlineData(true, false, false, false)]
    [InlineData(false, true, false, false)]
    [InlineData(false, false, true, false)]
    public void Only_a_whole_terminal_counts_as_one(bool input, bool output, bool error, bool terminal) => Assert.Equal(terminal, KeyboardPrompt.AtTerminal(input, output, error));

    [Theory]
    [InlineData("")]
    [InlineData("\n")]
    [InlineData("no\n")]
    [InlineData("abc\n")]
    public async Task Anything_but_yes_approves_nothing(string typed)
    {
        var api = Steps();
        _typed = typed;

        Assert.Equal(2, await Run(api, "approve", "abc"));

        Assert.Equal("/sindri/workshop", Assert.Single(api.Calls).Path);
    }

    [Fact]
    public async Task A_hash_of_other_steps_asks_nothing()
    {
        var api = Steps();
        _typed = "yes\n";

        Assert.Equal(2, await Run(api, "approve", "abd"));

        Assert.Empty(_asked.ToString());
        Assert.Equal("/sindri/workshop", Assert.Single(api.Calls).Path);
        Assert.Contains("SND-WORKSHOP-003", _error.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Approve_without_a_terminal_calls_nothing_and_names_the_way()
    {
        var api = new RoutedApi();
        _typed = "yes\n";
        _terminal = false;

        Assert.Equal(2, await Run(api, "approve", "abc"));

        Assert.Empty(api.Calls);
        Assert.Contains("a person approves at the keyboard (fix: run sindri workshop approve abc in a terminal)", _error.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("show", "extra")]
    [InlineData("approve")]
    [InlineData("approve", "abc", "--no-wait")]
    [InlineData("stop")]
    [InlineData("status", "--no-wait")]
    [InlineData("start", "extra")]
    [InlineData("approve", "abc", "--repo")]
    [InlineData("other")]
    [InlineData]
    public async Task Bad_usage_calls_nothing(params string[] args)
    {
        var api = new RoutedApi();

        Assert.Equal(2, await Run(api, args));
        Assert.Empty(api.Calls);
        Assert.Contains("usage: sindri workshop", _error.ToString(), StringComparison.Ordinal);
    }

    private const string Printed =
        "demo  '/work/demo'\n" +
        "  1. install  command\n" +
        "       run       npm ci\n" +
        "       dir       'web'\n" +
        "  2. api  server\n" +
        "       run       serve 'a b' {port} opens\n" +
        "       settings  '.env'\n" +
        "       sets      API_KEY, MODE\n" +
        "       ready     '/health'\n" +
        "       opens\n";

    private static RoutedApi Steps(string? doubt = null) => new RoutedApi().On("/sindri/workshop", HttpStatusCode.OK, new GetWorkshopResponse("demo", "/work/demo", "abc", Approved: false, Approval: null, Commit: new string('c', 40), doubt,
    [
        new WorkshopStep("install", WorkshopStepKind.Command, ["npm", "ci"], Dir: "web"),
        new WorkshopStep("api", WorkshopStepKind.Server, ["serve", "a b", "{port}", "opens"], Ready: "/health", Settings: ".env", Open: true),
    ], [new WorkshopSettingsView(".env", Found: true, ["API_KEY", "MODE"])]));

    private async Task<int> Run(RoutedApi api, params string[] args)
    {
        using var client = new ControlPlaneClient(_probe, SliceHarness.Json, handler: api);
        using var typed = new StringReader(_typed);
        return await new WorkshopVerbs(client, new Output(_out, _error, SliceHarness.Json), "/work/demo/src", new KeyboardPrompt(typed, _asked, _terminal), TimeProvider.System).Run(["workshop", .. args], TestContext.Current.CancellationToken);
    }
}
