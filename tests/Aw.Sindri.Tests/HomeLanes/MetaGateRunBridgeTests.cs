using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Infrastructure.Meta;
using Aw.Sindri.Infrastructure.Processes;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Workflow;

namespace Aw.Sindri.Tests.HomeLanes;

/// <summary>
/// The aw-meta gate bridge of 'meta_gate_run' (D12, boards PR 5) over a scripted aw-meta, in aw-meta's own '--json' shapes (camelCase keys, PascalCase enum values):
/// the team whose config names the repo's directory runs merge-check, gate-run or merge-run with '--team', no shell and the lane variables removed;
/// a repo no team names, or no aw-meta at all, is 'no team'; several teams, a repo outside the profile, exit 2 and JSON this build can't read are errors.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class MetaGateRunBridgeTests : MetaGatePortContract
{
    private const string Web = "/home/owner/repos/web";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    protected override IMetaGatePort CreateContractPort() => Runner(new FakeToolRunner((_, args) => args[0] switch
    {
        "team-list" => new ToolRun(ToolOutcome.Exited, 0, _oneTeam),
        "merge-check" when args[1] == "99" => new ToolRun(ToolOutcome.Exited, 1, """{"pr":99,"ready":false,"checks":[{"name":"gate","ok":false,"detail":"red"}]}"""),
        "merge-check" => new ToolRun(ToolOutcome.Exited, 0, """{"pr":42,"ready":true,"checks":[{"name":"gate","ok":true,"detail":"green"}]}"""),
        "gate-run" when args[1] == "99" => new ToolRun(ToolOutcome.Exited, 1, GatePass.Replace(""""verdict":"Pass"""", """"verdict":"Fail"""", StringComparison.Ordinal)),
        "gate-run" => new ToolRun(ToolOutcome.Exited, 0, GatePass),
        "merge-run" => new ToolRun(ToolOutcome.Exited, 0, """{"pr":42,"merged":true,"checks":[],"sha":"0123abc","queued":false}"""),
        _ => new ToolRun(ToolOutcome.Exited, 2, ""),
    }));

    private static MetaGateAsk Ask(MetaGateAction action, string? team = null, string repo = "web") => new(WorkflowRunId.From("wf@1:1"), repo, 42, action, team);

    private static InMemoryProfiles Profiles() => new()
    {
        Live = new LoadedProfile(new SindriProfile(1, "owner", Repos: [new RepoEntry("web", Web + "/"), new RepoEntry("api", "/home/owner/repos/api")]), ProfileHash.From(new string('a', 64)), "/p.yaml"),
    };

    private static JsonObject Team(string name, string repo, string layout = "named") =>
        new() { ["name"] = name, ["layout"] = layout, ["repo"] = repo, ["lanes"] = new JsonArray("boards"), ["metaSession"] = null, ["live"] = true, ["selected"] = false };

    private static string Teams(params JsonObject[] teams) => new JsonObject { ["teams"] = new JsonArray([.. teams]) }.ToJsonString();

    private static readonly string _oneTeam = Teams(Team("other", "/home/owner/repos/other"), Team("aw-dec16", Web));

    private static Func<string, IReadOnlyList<string>, ToolRun> Script(string teamList, string verbJson, int exitCode = 0) =>
        (_, args) => args[0] == "team-list" ? new ToolRun(ToolOutcome.Exited, 0, teamList) : new ToolRun(ToolOutcome.Exited, exitCode, verbJson);

    private static AwMetaGateRunner Runner(FakeToolRunner tool, Func<string, string?>? environment = null) => new(tool, Profiles(), environment ?? (static _ => null));

    private const string GatePass = """
        {"gate":{"pr":42,"head":"abc1234","main":"def5678","scopes":[],"steps":[{"name":"build","verdict":"Pass","log":"/logs/build.log","reruns":[]},{"name":"unit","verdict":"Pass","log":"/logs/unit.log","reruns":[]}],"verdict":"Pass","at":"2026-12-16T09:00:00Z","run":3,"tree":null,"stack":[]}}
        """;

    [Fact]
    public async Task The_team_whose_config_names_the_repo_runs_gate_run_with_its_name_in_the_repo_and_a_pass_is_passed()
    {
        var tool = new FakeToolRunner(Script(_oneTeam, GatePass));

        var verdict = (await Runner(tool).Run(Ask(MetaGateAction.Gate), Token)).Value;

        Assert.Equal(MetaGateOutcome.Passed, verdict.Outcome);
        Assert.Equal("aw-dec16", verdict.Team);
        Assert.Contains("PASS", verdict.Detail, StringComparison.Ordinal);
        Assert.Equal([new MetaGateCheck("build", Ok: true, "/logs/build.log"), new MetaGateCheck("unit", Ok: true, "/logs/unit.log")], verdict.Checks);
        Assert.Equal(2, tool.Calls.Count);
        Assert.Equal("aw-meta", tool.Calls[0].FileName);
        Assert.Equal(["team-list", "--json"], tool.Calls[0].Arguments, StringComparer.Ordinal);
        Assert.Equal(["gate-run", "42", "--json", "--team", "aw-dec16"], tool.Calls[1].Arguments, StringComparer.Ordinal);
        Assert.Equal(Infrastructure.RealPath.Of(Web) ?? Web, tool.WorkingDirectories[1]);
        var environment = tool.Calls[1].Environment!;
        Assert.True(environment.ContainsKey("AW_META_TEAM") && environment["AW_META_TEAM"] is null);
        Assert.True(environment.ContainsKey("AW_META_LANE") && environment["AW_META_LANE"] is null);
    }

    [Fact]
    public async Task A_red_or_conflicting_gate_is_failed_with_the_failing_step()
    {
        var red = GatePass.Replace("""{"name":"unit","verdict":"Pass""", """{"name":"unit","verdict":"Fail""", StringComparison.Ordinal).Replace("""],"verdict":"Pass""", """],"verdict":"Fail""", StringComparison.Ordinal);
        var conflict = GatePass.Replace("""],"verdict":"Pass""", """],"verdict":"Conflict""", StringComparison.Ordinal);

        var failed = (await Runner(new FakeToolRunner(Script(_oneTeam, red, exitCode: 1))).Run(Ask(MetaGateAction.Gate), Token)).Value;
        var conflicted = (await Runner(new FakeToolRunner(Script(_oneTeam, conflict, exitCode: 1))).Run(Ask(MetaGateAction.Gate), Token)).Value;

        Assert.Equal(MetaGateOutcome.Failed, failed.Outcome);
        Assert.False(failed.Checks.Single(static c => c.Name == "unit").Ok);
        Assert.Equal(MetaGateOutcome.Failed, conflicted.Outcome);
        Assert.Contains("CONFLICT", conflicted.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Merge_check_exit_1_is_failed_with_aw_metas_checks_and_ready_is_passed()
    {
        const string NotReady = """{"pr":42,"ready":false,"checks":[{"name":"ok-line","ok":false,"detail":"no OK at head abc1234"},{"name":"gate","ok":true,"detail":"run 3 passed"}]}""";
        var tool = new FakeToolRunner(Script(_oneTeam, NotReady, exitCode: 1));

        var notReady = (await Runner(tool).Run(Ask(MetaGateAction.Check), Token)).Value;
        var ready = (await Runner(new FakeToolRunner(Script(_oneTeam, """{"pr":42,"ready":true,"checks":[]}"""))).Run(Ask(MetaGateAction.Check), Token)).Value;

        Assert.Equal(MetaGateOutcome.Failed, notReady.Outcome);
        Assert.Equal([new MetaGateCheck("ok-line", Ok: false, "no OK at head abc1234"), new MetaGateCheck("gate", Ok: true, "run 3 passed")], notReady.Checks);
        Assert.Equal(["merge-check", "42", "--json", "--team", "aw-dec16"], tool.Calls[1].Arguments, StringComparer.Ordinal);
        Assert.Equal(MetaGateOutcome.Passed, ready.Outcome);
    }

    [Fact]
    public async Task Merge_run_merged_hands_on_the_sha_queued_is_passed_and_refused_is_failed()
    {
        var merged = (await Runner(new FakeToolRunner(Script(_oneTeam, """{"pr":42,"merged":true,"checks":[],"sha":"0123abc","announce":"MERGED #42","queued":false}"""))).Run(Ask(MetaGateAction.Merge), Token)).Value;
        var queued = (await Runner(new FakeToolRunner(Script(_oneTeam, """{"pr":42,"merged":false,"checks":[],"queued":true,"position":2}"""))).Run(Ask(MetaGateAction.Merge), Token)).Value;
        var refused = (await Runner(new FakeToolRunner(Script(_oneTeam, """{"pr":42,"merged":false,"checks":[{"name":"gate","ok":false,"detail":"no green gate at head"}],"queued":false}""", exitCode: 1))).Run(Ask(MetaGateAction.Merge), Token)).Value;

        Assert.Equal((MetaGateOutcome.Passed, "0123abc"), (merged.Outcome, merged.Sha));
        Assert.Equal(MetaGateOutcome.Passed, queued.Outcome);
        Assert.Contains("queue", queued.Detail, StringComparison.Ordinal);
        Assert.Null(queued.Sha);
        Assert.Equal(MetaGateOutcome.Failed, refused.Outcome);
        Assert.False(Assert.Single(refused.Checks).Ok);
    }

    [Fact]
    public async Task A_repo_no_team_names_is_no_team_and_runs_no_verb()
    {
        var tool = new FakeToolRunner(Script(Teams(Team("other", "/home/owner/repos/other")), GatePass));

        var verdict = (await Runner(tool).Run(Ask(MetaGateAction.Merge), Token)).Value;

        Assert.Equal(MetaGateOutcome.NoTeam, verdict.Outcome);
        Assert.Null(verdict.Team);
        Assert.Contains(Web, verdict.Detail, StringComparison.Ordinal);
        _ = Assert.Single(tool.Calls);
    }

    [Fact]
    public async Task No_aw_meta_on_the_path_is_no_team()
    {
        var verdict = (await Runner(new FakeToolRunner(ToolRun.Missing)).Run(Ask(MetaGateAction.Gate), Token)).Value;

        Assert.Equal(MetaGateOutcome.NoTeam, verdict.Outcome);
        Assert.Contains("aw-meta", verdict.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Two_teams_on_the_repo_need_a_named_team_and_a_named_team_must_gate_the_repo()
    {
        var two = Teams(Team("aw-dec16", Web), Team("aw-nov", Web + "/"));

        var unnamed = await Runner(new FakeToolRunner(Script(two, GatePass))).Run(Ask(MetaGateAction.Gate), Token);
        var tool = new FakeToolRunner(Script(two, GatePass));
        var named = await Runner(tool).Run(Ask(MetaGateAction.Gate, team: "aw-nov"), Token);
        var elsewhere = await Runner(new FakeToolRunner(Script(_oneTeam, GatePass))).Run(Ask(MetaGateAction.Gate, team: "other"), Token);

        Assert.True(unnamed.IsError);
        Assert.Contains("aw-dec16", unnamed.Error.Message, StringComparison.Ordinal);
        Assert.Contains("aw-nov", unnamed.Error.Message, StringComparison.Ordinal);
        Assert.Equal("aw-nov", named.Value.Team);
        Assert.Equal("aw-nov", tool.Calls[1].Arguments[^1]);
        Assert.True(elsewhere.IsError);
        Assert.Contains("other", elsewhere.Error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_legacy_team_runs_without_team_because_its_layout_has_no_teams_folder()
    {
        var tool = new FakeToolRunner(Script(Teams(Team("main", Web, layout: "legacy")), GatePass));

        var verdict = (await Runner(tool).Run(Ask(MetaGateAction.Gate), Token)).Value;

        Assert.Equal("main", verdict.Team);
        Assert.Equal(["gate-run", "42", "--json"], tool.Calls[1].Arguments, StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_repo_outside_the_profile_is_an_error_and_runs_nothing()
    {
        var tool = new FakeToolRunner(Script(_oneTeam, GatePass));

        var result = await Runner(tool).Run(Ask(MetaGateAction.Gate, repo: "mobile"), Token);

        Assert.True(result.IsError);
        Assert.Equal(SindriErrors.GraphBlockFailed.Code, result.Error.Code);
        Assert.Contains("mobile", result.Error.Message, StringComparison.Ordinal);
        Assert.Empty(tool.Calls);
    }

    [Fact]
    public async Task Exit_2_names_aw_metas_error_code_and_json_it_cannot_read_is_an_error()
    {
        var exit2 = await Runner(new FakeToolRunner((_, args) => args[0] == "team-list"
            ? new ToolRun(ToolOutcome.Exited, 0, _oneTeam)
            : new ToolRun(ToolOutcome.Exited, 2, "", "AW-META-004: pull request #42 is not open\n"))).Run(Ask(MetaGateAction.Merge), Token);
        var garbled = await Runner(new FakeToolRunner(Script(_oneTeam, """{"gate":{"verdict":17}}"""))).Run(Ask(MetaGateAction.Gate), Token);
        var timedOut = await Runner(new FakeToolRunner((_, args) => args[0] == "team-list" ? new ToolRun(ToolOutcome.Exited, 0, _oneTeam) : ToolRun.TimedOut)).Run(Ask(MetaGateAction.Gate), Token);

        Assert.Contains("merge-run exited 2", exit2.Error.Message, StringComparison.Ordinal);
        Assert.Contains("AW-META-004", exit2.Error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("not open", exit2.Error.Message, StringComparison.Ordinal);
        Assert.Contains("can't read", garbled.Error.Message, StringComparison.Ordinal);
        Assert.Contains("ran past", timedOut.Error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("/opt/aw/bin/aw-meta", "/opt/aw/bin/aw-meta")]
    [InlineData("bin/aw-meta", "aw-meta")]
    [InlineData("", "aw-meta")]
    public async Task Only_an_absolute_AW_SINDRI_AW_META_replaces_the_path_lookup(string set, string program)
    {
        var tool = new FakeToolRunner(Script(_oneTeam, GatePass));

        _ = await Runner(tool, name => name == "AW_SINDRI_AW_META" ? set : null).Run(Ask(MetaGateAction.Gate), Token);

        Assert.All(tool.Calls, c => Assert.Equal(program, c.FileName));
    }

    [Fact]
    public async Task Tilde_and_symlinked_repo_paths_match_team_list_through_RealPath()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var tildeProfiles = new InMemoryProfiles
        {
            Live = new LoadedProfile(new SindriProfile(1, "owner", Repos: [new RepoEntry("web", "~/repos/web")]), ProfileHash.From(new string('a', 64)), "/p.yaml"),
        };
        var tildeTeams = Teams(Team("aw-tilde", Path.Combine(home, "repos", "web")));
        var tildeTool = new FakeToolRunner(Script(tildeTeams, GatePass));

        var tildeVerdict = (await new AwMetaGateRunner(tildeTool, tildeProfiles, static _ => null).Run(Ask(MetaGateAction.Gate), Token)).Value;

        Assert.Equal(MetaGateOutcome.Passed, tildeVerdict.Outcome);
        Assert.Equal("aw-tilde", tildeVerdict.Team);

        var root = Path.Combine(Path.GetTempPath(), "aw-meta-symlink-" + RealTime.NewGuid().ToString("N"));
        var realDir = Path.Combine(root, "real-web");
        var linkDir = Path.Combine(root, "link-web");
        Directory.CreateDirectory(realDir);
        try
        {
            _ = Directory.CreateSymbolicLink(linkDir, realDir);
            var linkProfiles = new InMemoryProfiles
            {
                Live = new LoadedProfile(new SindriProfile(1, "owner", Repos: [new RepoEntry("web", realDir)]), ProfileHash.From(new string('a', 64)), "/p.yaml"),
            };
            var linkTool = new FakeToolRunner(Script(Teams(Team("aw-link", linkDir)), GatePass));

            var linkVerdict = (await new AwMetaGateRunner(linkTool, linkProfiles, static _ => null).Run(Ask(MetaGateAction.Gate), Token)).Value;

            Assert.Equal(MetaGateOutcome.Passed, linkVerdict.Outcome);
            Assert.Equal("aw-link", linkVerdict.Team);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Theory]
    [InlineData("team-list")]
    [InlineData("gate-run")]
    public async Task Tool_cancellation_throws_OperationCanceledException_instead_of_returning_block_failure(string cancelledVerb)
    {
        var tool = new FakeToolRunner((_, args) => args[0] == cancelledVerb
            ? ToolRun.Cancelled
            : new ToolRun(ToolOutcome.Exited, 0, _oneTeam));

        _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
            await Runner(tool).Run(Ask(MetaGateAction.Gate), Token));
    }

    [Fact]
    public async Task Missing_repo_directory_names_the_folder_instead_of_claiming_aw_meta_went_missing()
    {
        var tool = new FakeToolRunner((_, args) => args[0] == "team-list" ? new ToolRun(ToolOutcome.Exited, 0, _oneTeam) : ToolRun.Missing);

        var result = await Runner(tool).Run(Ask(MetaGateAction.Gate), Token);

        Assert.True(result.IsError);
        Assert.Contains("does not exist", result.Error.Message, StringComparison.Ordinal);
        Assert.Contains(Web, result.Error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Overlapping_gate_runs_for_the_same_team_and_pr_serialize_while_different_prs_overlap()
    {
        var activeFor42 = 0;
        var maxFor42 = 0;
        var entered42 = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var release42 = new ManualResetEventSlim(initialState: false);
        var entered43 = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var runner = Runner(new FakeToolRunner((file, args) =>
        {
            if (args[0] == "team-list")
            {
                return new ToolRun(ToolOutcome.Exited, 0, _oneTeam);
            }

            if (args[1] != "42")
            {
                _ = entered43.TrySetResult();
                return new ToolRun(ToolOutcome.Exited, 0, GatePass.Replace("\"pr\":42", "\"pr\":43", StringComparison.Ordinal));
            }

            var current = Interlocked.Increment(ref activeFor42);
            _ = Interlocked.Exchange(ref maxFor42, Math.Max(Volatile.Read(ref maxFor42), current));
            _ = entered42.TrySetResult();
            _ = release42.Wait(TimeSpan.FromSeconds(5), Token);
            _ = Interlocked.Decrement(ref activeFor42);
            return new ToolRun(ToolOutcome.Exited, 0, GatePass);
        }));

        var first42 = runner.Run(Ask(MetaGateAction.Gate), Token).AsTask();
        await entered42.Task.WaitAsync(TimeSpan.FromSeconds(5), Token);
        var second42 = runner.Run(Ask(MetaGateAction.Gate), Token).AsTask();
        var other43 = runner.Run(new MetaGateAsk(WorkflowRunId.From("wf@1:2"), "web", 43, MetaGateAction.Gate, Team: null), Token).AsTask();
        await entered43.Task.WaitAsync(TimeSpan.FromSeconds(5), Token);
        Assert.True((await other43).IsSuccess);
        Assert.False(second42.IsCompleted);
        release42.Set();
        Assert.All(await Task.WhenAll(first42, second42), static r => Assert.True(r.IsSuccess));
        Assert.Equal(1, maxFor42);
    }
}
