using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Aw.Sindri.Core.Boards.Definitions;
using Aw.Sindri.Core.Connections.Polling;
using Aw.Sindri.Core.Graph.Validation;
using Aw.Sindri.Features.PollConnections;
using Aw.Sindri.Host;
using Aw.Sindri.Host.Commands;
using Aw.Sindri.Infrastructure.Profile;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Connections;
using Aw.Sindri.Tests.Connections;
using Aw.Sindri.Tests.Ledger;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Boards;

/// <summary>
/// The shared board `templates/boards/idea-to-shipped/`: every workflow passes `sindri wf validate` with the settings of `acme/app`,
/// the event workflows start and stop where they should, and no file still names a template that the board replaced.
/// </summary>
public sealed partial class BoardWorkflowTemplatesValidationTests : IDisposable
{
    private static readonly string[] _events = ["event-pr-ci-failed", "event-pr-conflict", "event-pr-merged-settle", "event-pr-review-comment"];

    private static readonly string[] _searchedFolders = ["src", "tests", "scripts", "skills", "docs"];

    private static readonly HashSet<string> _searchedTypes = new([".cs", ".md", ".sh", ".mjs", ".yaml", ".yml", ".json"], StringComparer.Ordinal);

    private readonly TempHome _home = new();

    public void Dispose() => _home.Dispose();

    [Fact, Trait("Lane", "unit")]
    public void The_board_names_exactly_the_workflows_of_its_folder()
    {
        var board = BoardDefinition.Parse(SharedBoardFiles.Read(Path.Combine(SharedBoardFiles.Folder, "board.yaml")).ToJsonString());

        Assert.True(board.IsSuccess, board.IsError ? board.Error.ToString() : null);
        Assert.Equal(SharedBoardFiles.Slugs, board.Value.Workflows().Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal), StringComparer.Ordinal);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Every_workflow_of_the_board_passes_wf_validate_with_the_sample_settings()
    {
        foreach (var slug in SharedBoardFiles.Slugs)
        {
            var path = Path.Combine(_home.Path, slug + ".yaml");
            await File.WriteAllTextAsync(path, SharedBoardFiles.Render(slug).ToJsonString(), TestContext.Current.CancellationToken);
            var (exit, stdout, stderr) = await ValidateFile(path, Path.Combine(SharedBoardFiles.Root, "skills"));

            Assert.True(exit == 0, string.Create(CultureInfo.InvariantCulture, $"{slug} failed wf validate (exit {exit}): stdout={stdout} stderr={stderr}"));
            using var doc = JsonDocument.Parse(stdout);
            Assert.DoesNotContain(doc.RootElement.GetProperty("findings").EnumerateArray().ToList(), static f => string.Equals(f.GetProperty("severity").GetString(), "error", StringComparison.Ordinal));
        }
    }

    // The event comes from the real poller, so the filter can't ask for a word it never sends (#5974).
    [Theory, Trait("Lane", "unit")]
    [InlineData("failure", true)]
    [InlineData("timed_out", true)]
    [InlineData("success", false)]
    public async Task A_pull_request_starts_the_fix_only_when_its_checks_end_red(string checkRun, bool wanted)
    {
        var kind = new EventKind("github.pr.checks");
        var provider = new FakeProvider();
        provider.SetGitHubOpenPulls(GitHubFeedFixtures.OpenPull("acme/app", 42, "abc123", "2026-11-08T10:00:00Z"));
        provider.SetGitHubCheckRuns("abc123", GitHubFeedFixtures.CheckRuns(("build", "in_progress", null, null)));
        using var harness = PollerHarness.For("github", provider);
        var running = await harness.Poller.Poll(harness.Connection, kind, cursor: null, TestContext.Current.CancellationToken);
        provider.SetGitHubCheckRuns("abc123", GitHubFeedFixtures.CheckRuns(("build", "completed", checkRun, "2026-11-08T10:02:00Z")));
        var ended = await harness.Poller.Poll(harness.Connection, kind, running.Value.NextCursor, TestContext.Current.CancellationToken);

        var polled = Assert.Single(ended.Value.Events);
        var ours = polled with { Fields = new Dictionary<string, string>(polled.Fields, StringComparer.Ordinal) { ["author"] = "octocat" } };
        var trigger = Assert.Single(SharedBoardFiles.Render("event-pr-ci-failed")["nodes"]!.AsArray(), static n => n!["type"]!.GetValue<string>() == "connection_event");
        Assert.Equal(wanted, TriggerMatch.Wants(trigger!["config"]!["filter"]!.GetValue<string>(), ConnectionSamples.Name("github", "work"), ours));
    }

    // Two computers watch one repo with one login: the first line of the pull request says whose it is.
    [Theory, Trait("Lane", "unit")]
    [InlineData("Team: work", "Team: work | pr", true)]
    [InlineData("Team: work", "Team: linux | pr", false)]
    [InlineData("Team: work", "Team: work-two", false)]
    [InlineData("Team: linux", "Team: linux | pr", true)]
    [InlineData("none", "Team: linux | pr", true)]
    public void An_event_workflow_acts_only_on_a_pull_request_that_names_its_board(string firstLine, string body, bool taken)
    {
        foreach (var slug in _events)
        {
            var spec = SharedBoardFiles.Render(slug, SharedBoardFiles.Settings(firstLine));

            var ran = SharedBoardWalk.Run(spec, Answers(body, card: "crd-1", issue: "ENG-12"));

            Assert.True(taken == (ran[^1] != "ours"), $"{slug}: ran {string.Join(", ", ran)}");
        }
    }

    // why: most merged pull requests have no card, and a card may have no Linear issue: neither may fail the run (issue 5849)
    [Theory, Trait("Lane", "unit")]
    [InlineData("crd-1", "ENG-12", "settle has_card read_card has_issue close_linear done")]
    [InlineData("crd-1", null, "settle has_card read_card has_issue done")]
    [InlineData("", null, "settle has_card")]
    public void A_merge_moves_an_issue_only_when_the_pull_request_has_a_card_with_one(string card, string? issue, string steps)
    {
        var spec = SharedBoardFiles.Render("event-pr-merged-settle");

        var ran = SharedBoardWalk.Run(spec, Answers("Team: work", card, issue));

        Assert.Equal(steps, string.Join(' ', ran.SkipWhile(static id => id != "settle")));
        // board_card fails on a pull request no card holds, so board_settle looks the card up by the pull request
        Assert.Equal("{{merged.repo}}#{{merged.number}}", Node(spec, "settle")["config"]!["cardId"]!.GetValue<string>());
        // a move that fails for a card with an issue is a real failure
        Assert.Null(Node(spec, "close_linear")["onFailure"]);
    }

    // why: merging the pull request of a fix the judge called partial must not close its issue (issue 5960)
    [Fact, Trait("Lane", "unit")]
    public void A_partial_fix_never_becomes_the_cards_pull_request()
    {
        var spec = SharedBoardFiles.Render("triage-in-progress-bugfix");
        var edges = spec["edges"]!.AsArray().Where(static e => e!["from"]!.GetValue<string>() == "bugfix").Select(static e => $"{e!["output"]?.GetValue<string>()}>{e["to"]!.GetValue<string>()}");

        Assert.Equal(["resolved>link_pr", "partial>mark_partial", "unresolved>tell_unresolved"], edges, StringComparer.Ordinal);
        Assert.Equal("evidence", Node(spec, "mark_partial")["config"]!["kind"]!.GetValue<string>());
        Assert.Equal("{{bugfix.pr}}#not-proven", Node(spec, "mark_partial")["config"]!["reference"]!.GetValue<string>());
    }

    [Fact, Trait("Lane", "unit")]
    public void No_workflow_of_the_board_names_an_agent_program()
    {
        foreach (var path in Directory.EnumerateFiles(SharedBoardFiles.Folder, "*", SearchOption.AllDirectories))
        {
            Assert.DoesNotMatch(AgentProgram, File.ReadAllText(path));
        }

        foreach (var slug in SharedBoardFiles.Slugs)
        {
            var written = SharedBoardFiles.Read(SharedBoardFiles.FileOf(slug))["nodes"]!.AsArray().Select(static n => n!["config"]?["agent"]?.GetValue<string>()).OfType<string>();
            Assert.All(written, static agent => Assert.StartsWith("agents.", BoardDefinition.Setting(agent), StringComparison.Ordinal));
        }
    }

    [Fact, Trait("Lane", "unit")]
    public void No_workflow_of_the_board_limits_how_many_runs_work_at_once() =>
        Assert.All(SharedBoardFiles.Slugs, static slug =>
        {
            var spec = SharedBoardFiles.Read(SharedBoardFiles.FileOf(slug));
            Assert.Null(spec["maxRuns"]);
            Assert.Equal("unlimited", spec["concurrency"]?.GetValue<string>());
        });

    // Design packets, specs and team plans record what was built then, so they keep the old names.
    [Fact, Trait("Lane", "unit")]
    public void No_test_script_skill_or_page_names_a_removed_file()
    {
        var named = _searchedFolders
            .SelectMany(static top => Directory.EnumerateFiles(Path.Combine(SharedBoardFiles.Root, top), "*", SearchOption.AllDirectories))
            .Where(static path => Searched(Path.GetRelativePath(SharedBoardFiles.Root, path).Replace('\\', '/')) && RemovedFile.IsMatch(File.ReadAllText(path)));

        Assert.Empty(named);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Wf_write_verbs_accept_the_board_yaml_files_for_create_and_edit()
    {
        var verbs = new WfWriteVerbs(desk: null!, output: null!, new YamlToJsonConverter());

        var parsed = await verbs.ReadJson(SharedBoardFiles.FileOf("event-pr-ci-failed"), WfWriteVerbs.CreateUsage, TestContext.Current.CancellationToken);

        Assert.True(parsed.IsSuccess, parsed.IsError ? parsed.Error.ToString() : null);
        Assert.Equal("Event: PR CI Failed or Conflict -> Fix", parsed.Value!["name"]?.GetValue<string>());
    }

    private static bool Searched(string path) =>
        _searchedTypes.Contains(Path.GetExtension(path))
        && !path.Contains("/bin/", StringComparison.Ordinal) && !path.Contains("/obj/", StringComparison.Ordinal) && !path.Contains("/node_modules/", StringComparison.Ordinal)
        && !path.StartsWith("docs/superpowers/", StringComparison.Ordinal) && !path.StartsWith("docs/teams/", StringComparison.Ordinal) && !path.StartsWith("docs/sindri/convergence/", StringComparison.Ordinal)
        && !path.EndsWith(nameof(BoardWorkflowTemplatesValidationTests) + ".cs", StringComparison.Ordinal);

    private static JsonObject Node(JsonObject spec, string id) =>
        spec["nodes"]!.AsArray().Select(static n => n!.AsObject()).Single(n => string.Equals(n["id"]!.GetValue<string>(), id, StringComparison.Ordinal));

    private static Dictionary<string, JsonObject> Answers(string body, string card, string? issue)
    {
        var trigger = new JsonObject { ["repo"] = "acme/app", ["number"] = "42", ["url"] = "https://github.com/acme/app/pull/42" };
        return new(StringComparer.Ordinal)
        {
            ["checks"] = trigger,
            ["conflict"] = trigger,
            ["merged"] = trigger,
            ["comment"] = trigger,
            ["read_pr"] = new JsonObject { ["result"] = new JsonObject { ["body"] = body + "\n\nMore text." } },
            ["settle"] = new JsonObject { ["cardId"] = card },
            ["read_card"] = issue is null ? [] : new JsonObject { ["issueKey"] = issue },
        };
    }

    [GeneratedRegex(@"\b(claude|codex|gemini|antigravity)\b", RegexOptions.IgnoreCase | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex AgentProgram { get; }

    [GeneratedRegex(@"templates/workflows/boards|""workflows"", ""boards""|(idea-to-pr|bug-to-pr|pr-auto-settle|pr-babysitter-(core|checks|reviews|conflicts|filtered-v1))\.yaml", RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 5000)]
    private static partial Regex RemovedFile { get; }

    private async Task<(int Exit, string Stdout, string Stderr)> ValidateFile(string file, string skillsDir)
    {
        var collection = Composition.Compose(new ServiceCollection(), name => name switch
        {
            "AW_SINDRI_HOME" => _home.Path,
            "AW_SINDRI_SKILLS_DIR" => skillsDir,
            _ => null,
        }, new FakeTimeProvider());
        _ = collection.AddSingleton<IGraphWorld>(new KnownWorld());
        await using var provider = collection.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var stdout = new StringWriter();
        var stderr = new StringWriter();
        var output = new Output(stdout, stderr, scope.ServiceProvider.GetRequiredService<JsonSerializerOptions>());
        var exit = await WfValidateCommand.Run([file, "--json"], scope.ServiceProvider, output, TestContext.Current.CancellationToken);
        return (exit, stdout.ToString(), stderr.ToString());
    }

    private sealed class KnownWorld : IGraphWorld
    {
        public GraphLookup Repo(string name) => GraphLookup.Known;

        public GraphLookup Connection(string name) => GraphLookup.Known;

        public GraphLookup Memory(string name) => GraphLookup.Known;
    }
}
