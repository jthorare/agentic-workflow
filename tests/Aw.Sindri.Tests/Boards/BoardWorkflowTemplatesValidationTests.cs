using Aw.Sindri.Client;
using Aw.Sindri.Cli.Commands;
using Aw.Sindri.Client.Adapters;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Expressions;
using Aw.Sindri.Core.Graph.Validation;
using Aw.Sindri.Host;
using Aw.Sindri.Host.Commands;
using Aw.Sindri.Infrastructure.Profile;
using Aw.Sindri.Tests.Ledger;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Boards;

/// <summary>
/// Validates all 7 board lifecycle YAML workflow templates under `templates/workflows/boards/` (boards spec PR 6, TP-38):
/// runs `WfValidateCommand.Run` against the real `skills/` folder and asserts 0 `GRAPH-CYCLE-001`, 0 `GRAPH-TRIGGER-001`,
/// valid `run_skill`, `linear_move_state`, `meta_gate_run`, `board_settle`, and `workflow_call` / `run_workflow` bindings.
/// </summary>
public sealed class BoardWorkflowTemplatesValidationTests : IDisposable
{
    private static readonly string[] _templates =
    [
        "idea-to-pr.yaml",
        "bug-to-pr.yaml",
        "pr-babysitter-core.yaml",
        "pr-babysitter-checks.yaml",
        "pr-babysitter-reviews.yaml",
        "pr-babysitter-conflicts.yaml",
        "pr-auto-settle.yaml",
    ];

    private readonly TempHome _home = new();
    private readonly string _root = FindRepoRoot();

    public void Dispose() => _home.Dispose();

    [Fact, Trait("Lane", "integration")]
    public async Task All_seven_board_templates_pass_wf_validate_with_skills_and_zero_cycle_or_trigger_errors()
    {
        var templateDir = Path.Combine(_root, "templates", "workflows", "boards");
        var skillsDir = Path.Combine(_root, "skills");
        List<string> actual = [.. Directory.EnumerateFiles(templateDir, "*.yaml").Select(Path.GetFileName).OfType<string>().Order(StringComparer.Ordinal)];
        List<string> expected = [.. _templates.Order(StringComparer.Ordinal)];
        Assert.Equal(expected, actual);

        foreach (var fileName in _templates)
        {
            var path = Path.Combine(templateDir, fileName);
            var (exit, stdout, stderr) = await ValidateFile(path, skillsDir);
            Assert.True(exit == 0, string.Create(CultureInfo.InvariantCulture, $"{fileName} failed wf validate (exit {exit}): stdout={stdout} stderr={stderr}"));
            Assert.Equal(string.Empty, stderr);

            using var doc = JsonDocument.Parse(stdout);
            Assert.True(doc.RootElement.GetProperty("passed").GetBoolean(), $"{fileName} did not pass: {stdout}");
            Assert.StartsWith("sha256:", doc.RootElement.GetProperty("hash").GetString(), StringComparison.Ordinal);

            var findings = doc.RootElement.GetProperty("findings").EnumerateArray().ToList();
            Assert.DoesNotContain(findings, static f => string.Equals(f.GetProperty("code").GetString(), "GRAPH-CYCLE-001", StringComparison.Ordinal));
            Assert.DoesNotContain(findings, static f => string.Equals(f.GetProperty("code").GetString(), "GRAPH-TRIGGER-001", StringComparison.Ordinal));
            Assert.DoesNotContain(findings, static f => string.Equals(f.GetProperty("severity").GetString(), "error", StringComparison.Ordinal));
        }
    }

    [Fact, Trait("Lane", "unit")]
    public void Babysitter_split_graphs_bind_single_triggers_to_workflow_call_core()
    {
        var templateDir = Path.Combine(_root, "templates", "workflows", "boards");
        var core = LoadSpec(Path.Combine(templateDir, "pr-babysitter-core.yaml"));
        _ = Assert.Single(core.Nodes, static n => string.Equals(n.Type, "workflow_call", StringComparison.Ordinal));
        Assert.Contains(core.Nodes, static n => string.Equals(n.Type, "board_card", StringComparison.Ordinal));
        Assert.Contains(core.Nodes, static n => string.Equals(n.Type, "meta_gate_run", StringComparison.Ordinal));

        foreach (var callerFile in new[] { "pr-babysitter-checks.yaml", "pr-babysitter-reviews.yaml", "pr-babysitter-conflicts.yaml" })
        {
            var caller = LoadSpec(Path.Combine(templateDir, callerFile));
            _ = Assert.Single(caller.Nodes, static n => string.Equals(n.Type, "connection_event", StringComparison.Ordinal));
            var call = Assert.Single(caller.Nodes, static n => string.Equals(n.Type, "run_workflow", StringComparison.Ordinal));
            Assert.Equal("pr-babysitter-core", call.Config["workflow"]?.GetValue<string>());
        }
    }

    [Fact, Trait("Lane", "unit")]
    public void Bug_to_pr_is_unrolled_three_rounds_with_owner_escalation()
    {
        var templateDir = Path.Combine(_root, "templates", "workflows", "boards");
        var bug = LoadSpec(Path.Combine(templateDir, "bug-to-pr.yaml"));
        Assert.Equal(3, bug.Nodes.Count(static n => HasConfig(n, "run_skill", "skill", "review")));
        Assert.Equal(2, bug.Nodes.Count(static n => HasConfig(n, "run_skill", "skill", "address-review")));
        Assert.Contains(bug.Nodes, static n => string.Equals(n.Type, "ask_owner", StringComparison.Ordinal));
        Assert.Contains(bug.Nodes, static n => HasConfig(n, "linear_move_state", "state", "In Review"));
        Assert.Equal(1, ReportVersionOf(bug, "bug_fix"));
    }

    [Fact, Trait("Lane", "unit")]
    public void Board_templates_bind_card_and_pr_lookups_to_matching_trigger_shapes()
    {
        var templateDir = Path.Combine(_root, "templates", "workflows", "boards");
        var idea = LoadSpec(Path.Combine(templateDir, "idea-to-pr.yaml"));
        Assert.Contains(idea.Nodes, static n => HasConfig(n, "board_card", "cardId", "{{trigger.payload.cardId}}"));
        Assert.Equal(1, ReportVersionOf(idea, "ship_pr"));

        var core = LoadSpec(Path.Combine(templateDir, "pr-babysitter-core.yaml"));
        Assert.Contains(core.Nodes, static n => HasConfig(n, "board_card", "pr", "{{called.payload.repo}}#{{called.payload.prNumber}}"));
    }

    private static int? ReportVersionOf(GraphSpec spec, string node) =>
        spec.Nodes.Single(n => string.Equals(n.Id.Value, node, StringComparison.Ordinal)).Config["reportVersion"]?.GetValue<int>();

    // why: most merged pull requests have no card, and a card may have no Linear issue: neither may fail the run (issue 5849)
    [Fact, Trait("Lane", "unit")]
    public void Auto_settle_succeeds_for_a_merge_with_no_card_and_moves_only_a_card_that_has_an_issue()
    {
        var spec = LoadSpec(Path.Combine(_root, "templates", "workflows", "boards", "pr-auto-settle.yaml"));

        // board_card fails on a pull request no card holds, so the card is looked up by board_settle, which answers with an empty id
        Assert.Contains(spec.Nodes, static n => HasConfig(n, "board_settle", "cardId", "{{pr_merged.repo}}#{{pr_merged.number}}"));
        Assert.DoesNotContain(spec.Nodes, static n => n.Config.ContainsKey("pr") && string.Equals(n.Type, "board_card", StringComparison.Ordinal));
        Assert.Equal(["settle_card", "has_card", "read_card", "has_issue", "partial_fix", "fully_fixed", "move_done"], Chain(spec, "settle_card"));
        Assert.False(Holds(spec, "has_card", "settle_card.cardId", value: string.Empty));
        Assert.True(Holds(spec, "has_card", "settle_card.cardId", "crd-1"));
        Assert.False(Holds(spec, "has_issue", "read_card.issueKey", value: null));
        Assert.True(Holds(spec, "has_issue", "read_card.issueKey", "ENG-12"));

        // a move that fails for a card with an issue is a real failure
        Assert.Null(spec.Nodes.Single(static n => n.Id.Value == "move_done").OnFailure);
    }

    // why: merging the pull request of a fix the judge called partial must not close its issue (issue 5960)
    [Fact, Trait("Lane", "unit")]
    public void A_partial_fix_is_marked_on_its_card_and_auto_settle_leaves_its_issue_open()
    {
        var templateDir = Path.Combine(_root, "templates", "workflows", "boards");
        var bug = LoadSpec(Path.Combine(templateDir, "bug-to-pr.yaml"));
        var settle = LoadSpec(Path.Combine(templateDir, "pr-auto-settle.yaml"));

        var mark = Assert.Single(bug.Nodes, static n => HasConfig(n, "board_card_link", "reference", "{{bug_fix.pr}}#not-proven"));
        Assert.Equal("evidence", mark.Config["kind"]?.GetValue<string>());
        Assert.Contains(bug.Edges, e => e.From.Value == "bug_fix" && e.To.Value == mark.Id.Value && string.Equals(e.Output, "partial", StringComparison.Ordinal));
        Assert.DoesNotContain(bug.Edges, static e => e.From.Value == "bug_fix" && e.Output is null);
        Assert.Contains(bug.Edges, static e => e.From.Value == "bug_fix" && e.To.Value == "bug_unresolved" && string.Equals(e.Output, "unresolved", StringComparison.Ordinal));

        var when = settle.Nodes.Single(static n => n.Id.Value == "fully_fixed").Config["when"]!.GetValue<string>();
        Assert.True(ConditionExpression.TryParse(when, out var expression, out var error), error);
        Assert.False(expression!.Evaluate(static name => name == "partial_fix.result" ? JsonValue.Create(value: true) : null));
        Assert.True(expression.Evaluate(static name => name == "partial_fix.result" ? JsonValue.Create(value: false) : null));
        Assert.Contains("#not-proven", settle.Nodes.Single(static n => n.Id.Value == "partial_fix").Config["code"]!.GetValue<string>(), StringComparison.Ordinal);
    }

    private static List<string> Chain(GraphSpec spec, string from)
    {
        List<string> walked = [from];
        while (spec.Edges.SingleOrDefault(e => string.Equals(e.From.Value, walked[^1], StringComparison.Ordinal) && (e.Output is null || string.Equals(e.Output, "true", StringComparison.Ordinal))) is { } next)
        {
            walked.Add(next.To.Value);
        }

        return walked;
    }

    private static bool Holds(GraphSpec spec, string node, string reference, string? value)
    {
        var text = spec.Nodes.Single(n => string.Equals(n.Id.Value, node, StringComparison.Ordinal)).Config["when"]!.GetValue<string>();
        Assert.True(ConditionExpression.TryParse(text, out var expression, out var error), error);
        return expression!.Evaluate(name => string.Equals(name, reference, StringComparison.Ordinal) && value is not null ? JsonValue.Create(value) : null);
    }

    private static bool HasConfig(GraphNode node, string type, string key, string value) =>
        string.Equals(node.Type, type, StringComparison.Ordinal) && string.Equals(node.Config[key]?.GetValue<string>(), value, StringComparison.Ordinal);

    [Fact, Trait("Lane", "unit")]
    public async Task Wf_write_verbs_accept_yaml_board_templates_for_create_and_edit()
    {
        var path = Path.Combine(_root, "templates", "workflows", "boards", "idea-to-pr.yaml");
        var verbs = new WfWriteVerbs(desk: null!, output: null!, new YamlToJsonConverter());

        var parsed = await verbs.ReadJson(path, WfWriteVerbs.CreateUsage, TestContext.Current.CancellationToken);

        Assert.True(parsed.IsSuccess, parsed.IsError ? parsed.Error.ToString() : null);
        Assert.NotNull(parsed.Value);
        Assert.Equal("Idea to PR", parsed.Value!["name"]?.GetValue<string>());
    }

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

    private static GraphSpec LoadSpec(string yamlPath)
    {
        var problem = YamlToJson.TryConvert(File.ReadAllText(yamlPath), out var bytes);
        Assert.Null(problem);
        var parsed = GraphJson.Parse(Encoding.UTF8.GetString(bytes));
        Assert.True(parsed.IsSuccess, parsed.IsError ? parsed.Error.ToString() : null);
        return parsed.Value;
    }

    private static string FindRepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (Directory.Exists(Path.Combine(dir.FullName, "templates", "workflows", "boards"))
                && Directory.Exists(Path.Combine(dir.FullName, "skills")))
            {
                return dir.FullName;
            }
        }

        throw new InvalidOperationException("Could not locate repository root containing templates/workflows/boards and skills");
    }

    private sealed class KnownWorld : IGraphWorld
    {
        public GraphLookup Repo(string name) => GraphLookup.Known;

        public GraphLookup Connection(string name) => GraphLookup.Known;

        public GraphLookup Memory(string name) => GraphLookup.Known;
    }
}
