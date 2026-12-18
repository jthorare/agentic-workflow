using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Expressions;
using Aw.Sindri.Core.Graph.Interpolation;
using Aw.Sindri.Core.Graph.Schedule;
using Aw.Sindri.Core.Graph.Templates;
using Aw.Sindri.Core.Graph.Validation;
using Aw.Sindri.Infrastructure.Workflow.Code;
using Aw.Sindri.Testing.Workflow;
using Aw.Sindri.Tests.Graph.Blocks;
using Aw.Sindri.Tests.Workflow.Code;

namespace Aw.Sindri.Tests.Graph.Ops;

/// <summary>
/// The 'toolkit-maintenance-v1' starter (issue 5222, plan position 12): it pins the run, then its inventory step proposes at most one deletion, and only of
/// a target nothing could still depend on: no static caller, no optional pack link, no dynamic reference, usage known to be zero, and a deterministic
/// check that covers the same cases. Unknown usage never proves dead code. Each body is the exact text the template ships, compiled and run in process.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class ToolkitMaintenanceTests : IClassFixture<RoslynWarmup>
{
    private static readonly string[] _privateTypes = ["manual", "code", "condition", "run_agent", "notify"];

    /// <summary>Takes the warm-up so xUnit builds it before the first fact; the fixture's work is done in its constructor.</summary>
    /// <param name="warmup">The warm-up, already run.</param>
    public ToolkitMaintenanceTests(RoslynWarmup warmup)
    {
        ArgumentNullException.ThrowIfNull(warmup);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static GraphSpec Spec => GraphTemplates.Find("toolkit-maintenance-v1")!.Spec;

    private static JsonObject Dead(string path) => new()
    {
        ["path"] = path,
        ["callers"] = 0,
        ["packLinks"] = new JsonArray(),
        ["dynamicRefs"] = new JsonArray(),
        ["usageRuns"] = 0,
        ["coveredBy"] = "scripts/check-skills-toolkit.sh",
    };

    private static JsonNode Inventory(params JsonObject[] candidates) =>
        Run("inventory", new JsonObject { ["trigger"] = new JsonObject { ["payload"] = new JsonObject { ["repo"] = "toolkit", ["candidates"] = new JsonArray([.. candidates]) } } });

    private static string[] Reasons(JsonNode inventory, string path) =>
        [.. inventory["held"]!.AsArray().Single(h => h!["path"]!.GetValue<string>() == path)!["reasons"]!.AsArray().Select(static r => r!.GetValue<string>())];

    [Fact]
    public void A_target_nothing_depends_on_and_a_check_covers_is_the_one_pick()
    {
        var inventory = Inventory(Dead("skills/review/old-step.md"));

        Assert.Equal("skills/review/old-step.md", inventory["path"]!.GetValue<string>());
        Assert.Equal("scripts/check-skills-toolkit.sh", inventory["coveredBy"]!.GetValue<string>());
        Assert.Empty(inventory["held"]!.AsArray());
    }

    [Fact]
    public void A_target_an_optional_pack_links_is_held_naming_the_pack()
    {
        var target = Dead("skills/design-review/x.md");
        target["packLinks"] = new JsonArray("design");

        var inventory = Inventory(target);

        Assert.Equal(string.Empty, inventory["path"]!.GetValue<string>());
        Assert.Contains("pack: design", Reasons(inventory, "skills/design-review/x.md"), StringComparer.Ordinal);
    }

    [Fact]
    public void A_target_a_dynamic_caller_could_reach_is_held_naming_the_reference()
    {
        var target = Dead("scripts/old.sh");
        target["dynamicRefs"] = new JsonArray("config/hooks/hook-run.sh: \"$name\".sh");

        var inventory = Inventory(target);

        Assert.Equal(string.Empty, inventory["path"]!.GetValue<string>());
        Assert.Contains("dynamic: config/hooks/hook-run.sh: \"$name\".sh", Reasons(inventory, "scripts/old.sh"), StringComparer.Ordinal);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("\"many\"")]
    public void Unknown_usage_never_proves_dead_code(string? usage)
    {
        var target = Dead("scripts/old.sh");
        if (usage is null)
        {
            _ = target.Remove("usageRuns");
        }
        else
        {
            target["usageRuns"] = JsonNode.Parse(usage);
        }

        Assert.Contains("usage unknown", Reasons(Inventory(target), "scripts/old.sh"), StringComparer.Ordinal);
    }

    [Fact]
    public void Static_callers_recorded_use_and_no_covering_check_each_hold()
    {
        var called = Dead("a.sh");
        called["callers"] = 2;
        var used = Dead("b.sh");
        used["usageRuns"] = 7;
        var uncovered = Dead("c.sh");
        _ = uncovered.Remove("coveredBy");

        var inventory = Inventory(called, used, uncovered);

        Assert.Equal(string.Empty, inventory["path"]!.GetValue<string>());
        Assert.Contains("callers: 2", Reasons(inventory, "a.sh"), StringComparer.Ordinal);
        Assert.Contains("used in 7 runs", Reasons(inventory, "b.sh"), StringComparer.Ordinal);
        Assert.Contains("no check covers it", Reasons(inventory, "c.sh"), StringComparer.Ordinal);
    }

    [Fact]
    public void A_candidate_without_a_readable_path_is_held_as_path_missing_and_named_by_its_place()
    {
        var noPath = Dead("x");
        _ = noPath.Remove("path");
        var numberPath = Dead("x");
        numberPath["path"] = 7;

        var inventory = Inventory(noPath, numberPath);

        Assert.Equal(string.Empty, inventory["path"]!.GetValue<string>());
        Assert.Contains("path missing", Reasons(inventory, "candidate 1"), StringComparer.Ordinal);
        Assert.Contains("path missing", Reasons(inventory, "candidate 2"), StringComparer.Ordinal);
    }

    [Fact]
    public void Only_one_deletion_is_proposed_at_a_time_and_the_rest_wait()
    {
        var inventory = Inventory(Dead("a.md"), Dead("b.md"), Dead("c.md"));

        Assert.Equal("a.md", inventory["path"]!.GetValue<string>());
        Assert.Equal(["b.md", "c.md"], inventory["waiting"]!.AsArray().Select(static w => w!.GetValue<string>()), StringComparer.Ordinal);
    }

    [Theory]
    [InlineData("""{"candidates":[]}""", "the payload needs 'repo'")]
    [InlineData("""{"repo":"toolkit"}""", "the payload needs 'candidates'")]
    public void A_payload_without_a_repo_or_candidates_fails_at_inventory(string payload, string error)
    {
        var result = Execute("inventory", new JsonObject { ["trigger"] = new JsonObject { ["payload"] = JsonNode.Parse(payload) } });

        Assert.True(result.IsError);
        Assert.Contains(error, result.Error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void The_graph_pins_first_drafts_only_on_a_pick_cannot_publish_and_validates_with_its_code_compiled()
    {
        var spec = Spec;

        Assert.Equal("pin", spec.Nodes[1].Id.Value);
        Assert.All(spec.Nodes, n => Assert.Contains(n.Type, _privateTypes, StringComparer.Ordinal));
        Assert.Equal("manual", spec.Nodes[0].Type);
        var agent = spec.Nodes.Single(static n => n.Type == "run_agent");
        Assert.Equal(["outputs", "prompt", "repo", "timeout"], agent.Config.Select(static c => c.Key).Order(StringComparer.Ordinal), StringComparer.Ordinal);
        var prompt = agent.Config["prompt"]!.GetValue<string>();
        Assert.Contains("do not push and do not open a pull request", prompt, StringComparison.Ordinal);
        Assert.Contains("never run skill-evals.sh without --selftest, --lint-descriptions or --dry-run", prompt, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(spec.Edges, static e => e.Output == "true" && e.To.Value == "draft");
        var result = Validator().Validate(spec, GraphMode.Activate);
        Assert.True(result.Passed, string.Join("; ", result.Findings));
    }

    [Fact]
    public void The_pin_step_fails_the_run_naming_a_missing_pin()
    {
        var result = Execute("pin", new JsonObject { ["trigger"] = new JsonObject { ["payload"] = new JsonObject { ["graphRevision"] = "3" } } });

        Assert.True(result.IsError);
        Assert.Contains("evaluationPolicy", result.Error.Message, StringComparison.Ordinal);
    }

    private static GraphValidator Validator() => GraphFixtures.Validator(
        blocks: GraphBlockRegistry.Standard(new BlockFakes.RecordingNotifyPort(), new BlockFakes.ScriptedModelPort("{}"), more: [new CodeBlock(runner: null!), .. GraphBlockRegistry.SkillBlocks(new FakeSkillCatalog([]))]).Types,
        cron: (cron, zone) => CronExpression.TryParse(cron, zone, out _, out var problem) ? null : problem,
        condition: text => ConditionExpression.TryParse(text, out var expression, out var error) ? new ConditionParse(Error: null, expression!.References) : new ConditionParse(error, []),
        codeCheck: body => [.. new CodeCompiler().Compile(body, Token).Diagnostics.Select(static d => new CodeProblem(d.Line, d.Column, d.Id, d.Message))]);

    private static JsonNode Run(string nodeId, JsonObject scope)
    {
        var result = Execute(nodeId, scope);

        Assert.True(result.IsSuccess, result.IsError ? result.Error.Message : null);
        return JsonNode.Parse(result.Value)!;
    }

    private static Result<string> Execute(string nodeId, JsonObject scope)
    {
        var config = Spec.Nodes.Single(n => string.Equals(n.Id.Value, nodeId, StringComparison.Ordinal)).Config;
        var input = Template.Render(config["input"]!.GetValue<string>(), reference => Lookup(scope, reference));
        return InProcessCodePort.Execute(config["code"]!.GetValue<string>(), input?.ToJsonString() ?? "null", Token);
    }

    private static JsonNode? Lookup(JsonObject scope, string reference)
    {
        JsonNode? node = scope;
        foreach (var part in reference.Split('.'))
        {
            node = node is JsonObject map ? map[part] : null;
        }

        return node;
    }
}
