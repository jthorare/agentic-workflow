using Aw.Sindri.Client;
using Aw.Sindri.Cli.Commands;
using System.Net;
using System.Text.Json;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Worktrees;
using Aw.Sindri.Features.ListWorktrees;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.ContextCalls;

namespace Aw.Sindri.Tests.Commands;

/// <summary>'sindri worktree create' over a scripted API (#5154): the body it posts with and without --base, the usage refusals that post nothing, and the exit code of a refused base.</summary>
public sealed class WorktreeVerbsTests : IDisposable
{
    private static readonly FakeControlPlaneProbe _probe = FakeControlPlaneProbe.For(new ControlEndpoint(new Uri("http://127.0.0.1:7410"), 42, 3), new Ping(42, 3));

    private static readonly string _created = JsonSerializer.Serialize(
        new WorktreeView(WorktreeId.From("wt_0123456789ab"), "/wt/demo/bugfix-eng-1-a1", "demo", "bugfix/eng-1-a1", "git_worktree", Reclaimable: false, Tracked: true, Dirty: false, Merged: false, Missing: false, "human:cli", "0123456789abcdef0123456789abcdef01234567"),
        SliceHarness.Json);

    /// <summary>The answer of a control plane that predates --base: the tree is made, and no baseCommit says where.</summary>
    private const string OldBuildCreated = """{"worktreeId":"wt_0123456789ab","path":"/wt/demo/bugfix-eng-1-a1","repo":"demo","branch":"bugfix/eng-1-a1","strategy":"git_worktree","reclaimable":false,"tracked":true,"dirty":false,"merged":false,"missing":false,"owner":"human:cli"}""";

    [Fact, Trait("Lane", "unit")]
    public void A_tree_git_is_deleting_is_printed_as_being_removed_with_the_time_its_remove_began()
    {
        var removing = new WorktreeView(WorktreeId.From("wt_0123456789ab"), "/wt/demo/big", "demo", "feat/big", "git_worktree", Reclaimable: false, Tracked: true, Dirty: false, Merged: false, Missing: false, "human:cli",
            RemovingSince: new DateTimeOffset(2026, 12, 18, 21, 4, 5, TimeSpan.Zero));

        Assert.Equal("wt_0123456789ab  demo  feat/big  /wt/demo/big  being removed since 21:04:05 UTC", WorktreeVerbs.One(CliPayload<Contracts.Projects.Http.WorktreeView>.Read(removing)));
    }

    private readonly StringWriter _out = new();
    private readonly StringWriter _error = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        _out.Dispose();
        _error.Dispose();
    }

    private async Task<int> Run(ScriptedApi api, params string[] args)
    {
        using var client = new ControlPlaneClient(_probe, SliceHarness.Json, handler: api);
        return await new WorktreeVerbs(client, new Output(_out, _error, SliceHarness.Json)).Run(["worktree", .. args], Token);
    }

    private static JsonElement Body(ScriptedApi api) => JsonDocument.Parse(Assert.Single(api.Calls).Body).RootElement;

    private static string? Text(JsonElement body, string name) => body.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    [Fact, Trait("Lane", "unit")]
    public void A_timed_out_repo_is_reported_even_when_there_are_no_rows() =>
        Assert.Equal("Git timed out listing untracked worktrees in demo, other.\n", WorktreeVerbs.Lines(CliPayload<Contracts.Projects.Http.ListWorktreesResponse>.Read(new ListWorktreesResponse([], UnreadRepos: ["demo", "other"]))));

    [Fact, Trait("Lane", "unit")]
    public void A_tree_the_list_could_not_read_is_printed_as_not_read_in_time_and_never_as_reclaimable()
    {
        var unread = new WorktreeView(WorktreeId.From("wt_0123456789ab"), "/wt/demo/slow", "demo", "feat/slow", "git_worktree", Reclaimable: false, Tracked: true, Dirty: true, Merged: false, Missing: false, "human:cli", NotRead: true);

        Assert.Equal("wt_0123456789ab  demo  feat/slow  /wt/demo/slow  not read in time", WorktreeVerbs.One(CliPayload<Contracts.Projects.Http.WorktreeView>.Read(unread)));
        Assert.Equal(WorktreeVerbs.One(CliPayload<Contracts.Projects.Http.WorktreeView>.Read(unread)) + "\n1 worktree was not read in time: git did not answer, so nobody knows if it can go\n", WorktreeVerbs.Lines(CliPayload<Contracts.Projects.Http.ListWorktreesResponse>.Read(new ListWorktreesResponse([unread]))));
        Assert.DoesNotContain("git did not answer", WorktreeVerbs.Lines(CliPayload<Contracts.Projects.Http.ListWorktreesResponse>.Read(new ListWorktreesResponse([unread with { NotRead = false }]))), StringComparison.Ordinal);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("0123456789abcdef0123456789abcdef01234567")]
    [InlineData("origin/feat/pr")]
    [InlineData("release/1")]
    public async Task Create_with_base_posts_the_ref_as_base_and_prints_the_tree(string reference)
    {
        var api = new ScriptedApi((HttpStatusCode.OK, _created));

        var exit = await Run(api, "create", "bugfix/eng-1-a1", "--base", reference);

        Assert.True(exit == 0, _error.ToString());
        var (method, route, _) = Assert.Single(api.Calls);
        Assert.Equal(("POST", "/sindri/worktrees"), (method, route));
        Assert.Equal(("bugfix/eng-1-a1", reference), (Text(Body(api), "branch"), Text(Body(api), "base")));
        Assert.Equal("created wt_0123456789ab  demo  bugfix/eng-1-a1  /wt/demo/bugfix-eng-1-a1\n", _out.ToString().ReplaceLineEndings("\n"));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Create_with_reuse_clean_posts_the_flag_and_without_it_posts_false()
    {
        var with = new ScriptedApi((HttpStatusCode.OK, _created));
        var without = new ScriptedApi((HttpStatusCode.OK, _created));

        var exit = await Run(with, "create", "feat/x", "--reuse-clean");
        _ = await Run(without, "create", "feat/x");

        Assert.True(exit == 0, _error.ToString());
        Assert.True(Body(with).GetProperty("reuseClean").GetBoolean());
        Assert.False(Body(without).GetProperty("reuseClean").GetBoolean());
        Assert.Contains("[--reuse-clean]", WorktreeVerbs.Usage, StringComparison.Ordinal);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("list")]
    [InlineData("remove", "wt_0123456789ab")]
    public async Task Reuse_clean_on_another_verb_is_the_usage_error(params string[] args)
    {
        var api = new ScriptedApi((HttpStatusCode.OK, _created));

        var exit = await Run(api, [.. args, "--reuse-clean"]);

        Assert.Equal(2, exit);
        Assert.Empty(api.Calls);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Create_without_base_posts_no_base()
    {
        var api = new ScriptedApi((HttpStatusCode.OK, _created));

        var exit = await Run(api, "create", "bugfix/eng-1-a1", "--issue", "ENG-1", "--repo", "demo");

        Assert.True(exit == 0, _error.ToString());
        Assert.Null(Text(Body(api), "base"));
        Assert.Equal(("ENG-1", "demo"), (Text(Body(api), "issue"), Text(Body(api), "repo")));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Create_with_base_and_json_prints_the_answer_as_it_came()
    {
        var api = new ScriptedApi((HttpStatusCode.OK, _created));

        var exit = await Run(api, "create", "--json", "--base", "release/1", "bugfix/eng-1-a1");

        Assert.True(exit == 0, _error.ToString());
        Assert.Equal("release/1", Text(Body(api), "base"));
        Assert.Equal("/wt/demo/bugfix-eng-1-a1", JsonDocument.Parse(_out.ToString()).RootElement.GetProperty("path").GetString());
        Assert.Equal("0123456789abcdef0123456789abcdef01234567", JsonDocument.Parse(_out.ToString()).RootElement.GetProperty("baseCommit").GetString());
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("create", "bugfix/eng-1-a1", "--base", "release/1")]
    [InlineData("create", "bugfix/eng-1-a1", "--base", "release/1", "--json")]
    public async Task Create_with_base_fails_when_an_older_control_plane_answers_without_a_base_commit(params string[] args)
    {
        var api = new ScriptedApi((HttpStatusCode.OK, OldBuildCreated));

        var exit = await Run(api, args);

        Assert.Equal(2, exit);
        Assert.Empty(_out.ToString());
        var error = _error.ToString();
        Assert.StartsWith("SND-WT-002 ", error, StringComparison.Ordinal);
        Assert.Contains("/wt/demo/bugfix-eng-1-a1", error, StringComparison.Ordinal);
        Assert.Contains("sindri restart", error, StringComparison.Ordinal);
        Assert.Contains("sindri worktree remove wt_0123456789ab", error, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Create_without_base_takes_the_answer_of_an_older_control_plane()
    {
        var api = new ScriptedApi((HttpStatusCode.OK, OldBuildCreated));

        var exit = await Run(api, "create", "bugfix/eng-1-a1");

        Assert.True(exit == 0, _error.ToString());
        Assert.StartsWith("created wt_0123456789ab", _out.ToString(), StringComparison.Ordinal);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("create", "feat/x", "--base")]
    [InlineData("create", "--base", "main")]
    [InlineData("create", "feat/x", "main")]
    [InlineData("list", "--base", "main")]
    [InlineData("remove", "wt_0123456789ab", "--base", "main")]
    [InlineData("sweep", "--base", "main")]
    public async Task A_base_without_a_value_or_on_another_verb_is_the_usage_error_and_posts_nothing(params string[] args)
    {
        var api = new ScriptedApi((HttpStatusCode.OK, _created));

        var exit = await Run(api, args);

        Assert.Equal(2, exit);
        Assert.Empty(api.Calls);
        Assert.Contains(WorktreeVerbs.Usage, _error.ToString(), StringComparison.Ordinal);
        Assert.Contains("[--base <ref>]", WorktreeVerbs.Usage, StringComparison.Ordinal);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData(HttpStatusCode.BadRequest, "SND-WT-001", "400")]
    [InlineData(HttpStatusCode.NotFound, "SND-WT-008", "404")]
    [InlineData(HttpStatusCode.Conflict, "SND-WT-002", "409")]
    public async Task A_base_the_server_refuses_is_exit_2_with_the_code(HttpStatusCode status, string code, string number)
    {
        var api = new ScriptedApi((status, $$"""{"type":"x","title":"{{code}}","status":{{number}},"detail":"the base is refused"}"""));

        var exit = await Run(api, "create", "feat/x", "--base", "--detach");

        Assert.Equal(2, exit);
        Assert.Equal("--detach", Text(Body(api), "base"));   // why: the CLI passes the value on as it is; the server is the one check (SND-WT-001), so no caller gets past it
        Assert.Contains(code, _error.ToString(), StringComparison.Ordinal);
    }
}
