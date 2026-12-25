using System.Globalization;
using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Home;
using Aw.Sindri.Infrastructure.Home;
using Aw.Sindri.Infrastructure.Processes;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.HomeLanes;

/// <summary>
/// The aw-meta adapter of the home-lanes collector (home spec §3.3, §8) against the reader contract, on aw-meta's own JSON shapes (camelCase keys, PascalCase enum values),
/// and its edges: exit 1 still parses, exit 2, a missing program or JSON this build can't read is unavailable, team-list is optional, and it only ever runs the four reads.
/// A missing program and a box with no team are not set up; every other failure, teams that are not live included, is not (issue 5250).
/// </summary>
[Lane(TestLane.Unit)]
public sealed class AwMetaTeamReaderTests : MetaTeamReaderContract
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Exit_1_with_attention_still_parses()
    {
        var read = await Reader(Script(Team, exitCode: 1)).Read(Token);

        Assert.Null(read.Unavailable);
        Assert.Equal(2, read.Lanes.Count);
    }

    [Theory]
    [InlineData("lanes-context")]
    [InlineData("status")]
    [InlineData("usage")]
    public async Task Exit_2_from_any_read_makes_the_team_unavailable(string command)
    {
        var json = Script(Team);
        var read = await Reader((file, args) => args[0] == command ? new ToolRun(ToolOutcome.Exited, 2, "") : json(file, args)).Read(Token);

        Assert.Contains($"aw-meta {command} exited 2", read.Unavailable, StringComparison.Ordinal);
        Assert.Empty(read.Lanes);
    }

    [Fact]
    public async Task Json_this_build_cannot_read_is_unavailable_not_a_crash()
    {
        var json = Script(Team);
        var read = await Reader((file, args) => args[0] == "status" ? new ToolRun(ToolOutcome.Exited, 0, """{"mergeQueue":[{"pr":"not a number"}]}""") : json(file, args)).Read(Token);

        Assert.StartsWith("aw-meta printed JSON this build can't read", read.Unavailable, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_team_list_that_fails_leaves_the_repository_unknown()
    {
        var json = Script(Team);
        var read = await Reader((file, args) => args[0] == "team-list" ? new ToolRun(ToolOutcome.Exited, 2, "") : json(file, args)).Read(Token);

        Assert.Null(read.Unavailable);
        Assert.Null(read.RepoDirectory);
        Assert.Equal(2, read.MergeQueue.Count);
    }

    [Fact]
    public async Task It_runs_only_the_four_reads_with_json_and_the_program_the_environment_names()
    {
        var runner = new FakeToolRunner(Script(Team));
        var reader = new AwMetaTeamReader(runner, name => name == AwMetaTeamReader.ProgramVariable ? "/opt/aw/aw-meta" : null);

        _ = await reader.Read(Token);

        Assert.Equal(["lanes-context --json", "status --json", "usage --json", "team-list --json"], [.. runner.Calls.Select(static c => string.Join(' ', c.Arguments))]);
        Assert.All(runner.Calls, static c => Assert.Equal("/opt/aw/aw-meta", c.FileName));
    }

    [Theory]
    [InlineData("bin/aw-meta")]
    [InlineData("aw-meta-dev")]
    public async Task A_non_absolute_program_override_is_ignored_and_falls_back_to_PATH(string overrideValue)
    {
        var runner = new FakeToolRunner(Script(Team));
        var reader = new AwMetaTeamReader(runner, name => name == AwMetaTeamReader.ProgramVariable ? overrideValue : null);

        _ = await reader.Read(Token);

        Assert.All(runner.Calls, static c => Assert.Equal("aw-meta", c.FileName));
    }

    [Fact]
    public async Task A_board_read_asks_owner_for_the_named_team_and_reads_its_open_questions()
    {
        const string Owner = """{"questions":[{"number":4,"askedBy":"aw-dec15-boards","text":"ship it?","askedAt":"2026-12-15T09:00:00+00:00"},{"number":3,"askedBy":"aw-dec15-ui","text":"old","askedAt":"2026-12-15T08:00:00+00:00","answer":"yes"}]}""";
        var runner = new FakeToolRunner((_, args) => args[0] == "owner" ? new ToolRun(ToolOutcome.Exited, 0, Owner) : new ToolRun(ToolOutcome.Exited, 2, ""));

        var board = await new AwMetaTeamReader(runner, static _ => null).ReadBoard("aw-dec15", Token);

        Assert.Equal(["owner --json --team aw-dec15 --all"], [.. runner.Calls.Select(static c => string.Join(' ', c.Arguments))]);
        Assert.Equal(MetaReadOutcome.Cli, board.Outcome);
        Assert.Equal(new MetaOwnerQuestion(4, "aw-dec15-boards", "ship it?", new DateTimeOffset(2026, 12, 15, 9, 0, 0, TimeSpan.Zero), Answer: null, AnsweredAt: null), Assert.Single(board.OwnerQuestions));
        Assert.Equal((3, "yes"), (Assert.Single(board.AnsweredQuestions).Number, board.AnsweredQuestions[0].Answer ?? ""));
    }

    [Fact]
    public async Task A_board_read_that_names_no_team_reads_the_team_aw_meta_selected_and_says_which()
    {
        var teams = Script(Team);
        var runner = new FakeToolRunner((file, args) => args[0] == "owner" ? new ToolRun(ToolOutcome.Exited, 0, """{"questions":[]}""") : teams(file, args));

        var board = await new AwMetaTeamReader(runner, static _ => null).ReadBoard(team: null, Token);

        Assert.Equal((MetaReadOutcome.Cli, "sindri-v3"), (board.Outcome, board.Team));
        Assert.Equal(["team-list --json", "owner --json --team sindri-v3 --all"], [.. runner.Calls.Select(static c => string.Join(' ', c.Arguments))]);
    }

    // why: the one team on the box is not the one AW_META_TEAM asks for, so its name must not stand in for the team that was read
    [Theory]
    [InlineData("""{"teams":[{"name":"aa","selected":false}]}""")]
    [InlineData("""{"teams":[{"name":"(unnamed)","selected":true}]}""")]
    [InlineData("""{"teams":["aa"]}""")]
    [InlineData("not json")]
    public async Task A_board_read_names_no_team_when_aw_meta_does_not_say_which_is_selected(string teamList)
    {
        var board = await Reader((_, args) => new ToolRun(ToolOutcome.Exited, 0, args[0] == "owner" ? """{"questions":[]}""" : teamList)).ReadBoard(team: null, Token);

        Assert.Equal(MetaReadOutcome.Cli, board.Outcome);
        Assert.Null(board.Team);
    }

    [Fact]
    public async Task A_gate_read_takes_the_pull_request_from_the_merge_queue()
    {
        var gate = await Reader(Script(Team)).ReadPrGate(team: null, 3101, Token);
        var none = await Reader(Script(Team)).ReadPrGate(team: null, 77, Token);

        Assert.Equal((MetaReadOutcome.Cli, "sindri-v3-ui", "none", true), (gate.Outcome, gate.ReadyFrom, gate.Gate, gate.HandedToGithub));
        Assert.Equal(MetaPrGate.Empty(77, team: null, MetaReadOutcome.Cli, problem: null), none);
    }

    [Fact]
    public async Task A_refused_team_runs_nothing()
    {
        var runner = new FakeToolRunner(Script(Team));

        _ = await new AwMetaTeamReader(runner, static _ => null).ReadBoard("--all", Token);

        Assert.Empty(runner.Calls);
    }

    // What aw-meta prints on a box with no team: every team command exits 2 with AW-META-002 on stderr, and team-list says there is none.
    [Fact]
    public async Task A_box_with_no_team_is_not_set_up()
    {
        var reader = Reader(Exits2With("""{"teams":[]}"""));

        var lanes = await reader.Read(Token);
        var board = await reader.ReadBoard(team: null, Token);

        Assert.Equal((true, "aw-meta has no team on this box"), (lanes.NotSetUp, lanes.Unavailable));
        Assert.Equal((MetaReadOutcome.NotSetUp, "aw-meta has no team on this box"), (board.Outcome, board.Problem));
    }

    [Fact]
    public async Task A_board_read_without_the_program_is_not_set_up_and_says_how_to_install_it()
    {
        var board = await new AwMetaTeamReader(new FakeToolRunner(ToolRun.Missing), static _ => null).ReadBoard(team: null, Token);

        Assert.Equal(MetaReadOutcome.NotSetUp, board.Outcome);
        Assert.Contains("install aw-meta", board.Problem, StringComparison.Ordinal);
    }

    // why: aw-meta prints live: false for a stopped team, a damaged meta.db and an unreadable sessions folder alike, so teams that are not live stay a failure
    [Theory]
    [InlineData("""{"teams":[{"name":"aa","metaSession":"aa-meta","live":true,"selected":false},{"name":"bb","metaSession":"bb-meta","live":true,"selected":false}]}""")]
    [InlineData("""{"teams":[{"name":"aa","live":false,"selected":false},{"name":"bb","live":false,"selected":false}]}""")]
    [InlineData("""{"teams":null}""")]
    [InlineData("{}")]
    [InlineData("[]")]
    [InlineData("not json")]
    public async Task Exit_2_stays_a_failure_unless_aw_meta_lists_no_team(string teamList)
    {
        var reader = Reader(Exits2With(teamList));

        var lanes = await reader.Read(Token);
        var board = await reader.ReadBoard(team: null, Token);

        Assert.Equal((false, "aw-meta lanes-context exited 2"), (lanes.NotSetUp, lanes.Unavailable));
        Assert.Equal((MetaReadOutcome.Unavailable, "aw-meta owner exited 2"), (board.Outcome, board.Problem));
    }

    [Fact]
    public async Task A_read_that_runs_out_of_time_or_prints_bad_json_is_a_failure_though_no_team_is_listed()
    {
        static Func<string, IReadOnlyList<string>, ToolRun> Answers(ToolRun run) => (_, args) => args[0] == "team-list" ? new ToolRun(ToolOutcome.Exited, 0, """{"teams":[]}""") : run;

        foreach (var run in new[] { ToolRun.TimedOut, new ToolRun(ToolOutcome.Exited, 0, "not json") })
        {
            Assert.False((await Reader(Answers(run)).Read(Token)).NotSetUp);
            Assert.Equal(MetaReadOutcome.Unavailable, (await Reader(Answers(run)).ReadBoard(team: null, Token)).Outcome);
        }
    }

    [Fact]
    public async Task ReadLiveTeams_lists_only_live_teams_even_when_none_is_selected()
    {
        const string Json = """{"teams":[{"name":"alpha","live":true,"selected":false},{"name":"stopped","live":false,"selected":false},{"name":"beta","live":true,"selected":false}]}""";
        var runner = new FakeToolRunner((_, _) => new ToolRun(ToolOutcome.Exited, 0, Json));

        var teams = await new AwMetaTeamReader(runner, static _ => null).ReadLiveTeams(Token);

        Assert.Equal(["team-list --json"], [.. runner.Calls.Select(static c => string.Join(' ', c.Arguments))]);
        Assert.Equal(MetaReadOutcome.Cli, teams.Outcome);
        Assert.Equal(["alpha", "beta"], teams.Teams, StringComparer.Ordinal);
    }

    [Fact]
    public async Task ReadLiveTeams_is_not_set_up_when_aw_meta_is_missing_or_has_no_team()
    {
        var missing = await new AwMetaTeamReader(new FakeToolRunner(ToolRun.Missing), static _ => null).ReadLiveTeams(Token);
        var empty = await Reader((_, _) => new ToolRun(ToolOutcome.Exited, 0, """{"teams":[]}""")).ReadLiveTeams(Token);

        Assert.Equal(MetaReadOutcome.NotSetUp, missing.Outcome);
        Assert.Equal((MetaReadOutcome.NotSetUp, "aw-meta has no team on this box"), (empty.Outcome, empty.Problem));
    }

    [Theory]
    [InlineData("""{"teams":null}""")]
    [InlineData("{}")]
    [InlineData("not json")]
    public async Task ReadLiveTeams_is_unavailable_on_bad_json_or_exit_2_and_empty_when_all_stopped(string badJson)
    {
        var stopped = await Reader((_, _) => new ToolRun(ToolOutcome.Exited, 0, """{"teams":[{"name":"alpha","live":false,"selected":false}]}""")).ReadLiveTeams(Token);
        var bad = await Reader((_, _) => new ToolRun(ToolOutcome.Exited, 0, badJson)).ReadLiveTeams(Token);
        var exited = await Reader((_, _) => new ToolRun(ToolOutcome.Exited, 2, "")).ReadLiveTeams(Token);

        Assert.Equal(MetaReadOutcome.Cli, stopped.Outcome);
        Assert.Empty(stopped.Teams);
        Assert.Equal(MetaReadOutcome.Unavailable, bad.Outcome);
        Assert.Equal((MetaReadOutcome.Unavailable, "aw-meta team-list exited 2"), (exited.Outcome, exited.Problem));
    }

    private static Func<string, IReadOnlyList<string>, ToolRun> Exits2With(string teamList) =>
        (_, args) => args[0] == "team-list" ? new ToolRun(ToolOutcome.Exited, 0, teamList) : new ToolRun(ToolOutcome.Exited, 2, "");

    protected override IMetaTeamReader Create(MetaTeamRead team) =>
        team.Unavailable is null ? Reader(Script(team)) : new AwMetaTeamReader(new FakeToolRunner(team.NotSetUp ? ToolRun.Missing : ToolRun.TimedOut), static _ => null);

    private static AwMetaTeamReader Reader(Func<string, IReadOnlyList<string>, ToolRun> script) => new(new FakeToolRunner(script), static _ => null);

    // aw-meta's answers for a team, in the shapes the spec checked on 2026-11-12 (and the C# records in src/Meta): every key aw-meta prints, the optional ones left out when null.
    private static Func<string, IReadOnlyList<string>, ToolRun> Script(MetaTeamRead team, int exitCode = 0)
    {
        var lanes = new JsonArray([.. team.Lanes.Select(l => (JsonNode)Drop(new JsonObject
        {
            ["lane"] = l.Lane, ["session"] = l.Session, ["transcript"] = l.Session is null ? null : "/home/owner/.claude/projects/x/" + l.Session + ".jsonl",
            ["tokens"] = l.Tokens, ["lastActivity"] = "2026-11-12T09:00:00+00:00", ["threshold"] = l.Threshold, ["verdict"] = l.Verdict,
            ["reason"] = l.Tokens is null ? "no transcript" : null,
        }))]);
        var context = new JsonObject { ["recycleAt"] = team.RecycleAt, ["lanes"] = lanes, ["attention"] = exitCode == 1 };
        var status = new JsonObject
        {
            ["obligations"] = new JsonArray(),
            ["mergeQueue"] = new JsonArray([.. team.MergeQueue.Select(q => (JsonNode)Drop(new JsonObject { ["pr"] = q.Pr, ["from"] = q.From, ["gate"] = q.Gate, ["github"] = q.Github }))]),
            ["ownerQueue"] = new JsonArray(),
            ["lanes"] = new JsonObject
            {
                ["version"] = 3,
                ["entries"] = new JsonArray([.. team.Lanes.Where(static l => l.SessionName is not null).Select(l => (JsonNode)new JsonObject { ["lane"] = l.Lane, ["sessionName"] = l.SessionName, ["session"] = l.Session, ["source"] = "team" })]),
            },
        };
        var usage = new JsonObject
        {
            ["subjects"] = new JsonArray([.. team.Usage.Select(u => (JsonNode)Drop(new JsonObject
            {
                ["subject"] = u.Subject, ["state"] = u.State, ["kind"] = u.Kind, ["resetsAt"] = u.ResetsAt?.ToString("O", CultureInfo.InvariantCulture), ["agent"] = u.Agent,
                ["signalNote"] = "pane",
            }))]),
            ["attention"] = exitCode == 1,
        };
        var teams = Teams(team);
        return (_, args) => args[0] switch
        {
            "lanes-context" => new ToolRun(ToolOutcome.Exited, exitCode, context.ToJsonString()),
            "status" => new ToolRun(ToolOutcome.Exited, 0, status.ToJsonString()),
            "usage" => new ToolRun(ToolOutcome.Exited, exitCode, usage.ToJsonString()),
            "team-list" => new ToolRun(ToolOutcome.Exited, 0, teams.ToJsonString()),
            _ => new ToolRun(ToolOutcome.Exited, 2, ""),
        };
    }

    private static JsonObject Teams(MetaTeamRead team) => new()
    {
        ["teams"] = new JsonArray(
            new JsonObject { ["name"] = "other", ["layout"] = "warp", ["repo"] = "/home/owner/repos/other", ["lanes"] = new JsonArray(), ["live"] = false, ["selected"] = false },
            new JsonObject { ["name"] = "sindri-v3", ["layout"] = "warp", ["repo"] = team.RepoDirectory, ["lanes"] = new JsonArray("meta"), ["metaSession"] = "sindri-v3-meta", ["live"] = true, ["selected"] = true }),
    };

    // aw-meta leaves a null optional key out (JsonIgnoreCondition.WhenWritingNull)
    private static JsonObject Drop(JsonObject node)
    {
        foreach (var key in node.Where(static p => p.Value is null).Select(static p => p.Key).ToList())
        {
            _ = node.Remove(key);
        }

        return node;
    }
}
