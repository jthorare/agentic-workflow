using System.Globalization;
using System.Text;
using System.Text.Json;
using Aw.Sindri.Core.Graph;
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
    public void Bug_to_pr_is_unrolled_and_pr_auto_settle_uses_board_settle()
    {
        var templateDir = Path.Combine(_root, "templates", "workflows", "boards");
        var bug = LoadSpec(Path.Combine(templateDir, "bug-to-pr.yaml"));
        Assert.Equal(3, bug.Nodes.Count(static n => string.Equals(n.Type, "run_skill", StringComparison.Ordinal) && string.Equals(n.Config["skill"]?.GetValue<string>(), "review", StringComparison.Ordinal)));
        Assert.Equal(2, bug.Nodes.Count(static n => string.Equals(n.Type, "run_skill", StringComparison.Ordinal) && string.Equals(n.Config["skill"]?.GetValue<string>(), "address-review", StringComparison.Ordinal)));
        Assert.Contains(bug.Nodes, static n => string.Equals(n.Type, "ask_owner", StringComparison.Ordinal));
        Assert.Contains(bug.Nodes, static n => string.Equals(n.Type, "linear_move_state", StringComparison.Ordinal) && string.Equals(n.Config["state"]?.GetValue<string>(), "In Review", StringComparison.Ordinal));

        var settle = LoadSpec(Path.Combine(templateDir, "pr-auto-settle.yaml"));
        Assert.Contains(settle.Nodes, static n => string.Equals(n.Type, "board_settle", StringComparison.Ordinal));
        Assert.Contains(settle.Nodes, static n => string.Equals(n.Type, "meta_gate_run", StringComparison.Ordinal));
        Assert.Contains(settle.Nodes, static n => string.Equals(n.Type, "linear_move_state", StringComparison.Ordinal) && string.Equals(n.Config["state"]?.GetValue<string>(), "Done", StringComparison.Ordinal));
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
