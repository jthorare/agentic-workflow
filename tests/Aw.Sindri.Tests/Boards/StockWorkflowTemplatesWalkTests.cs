using System.Text.Json.Nodes;
using Aw.Sindri.Infrastructure.Profile;
using Aw.Sindri.Testing.Workflow;

namespace Aw.Sindri.Tests.Boards;

/// <summary>
/// What `sindri wf test` found in the stock workflow templates under `templates/workflows/stock/` and `wf validate` can't see:
/// a node that fails and continues but is read later (the reader fails with SND-GRAPH-131), a run_skill input that resolves to a number
/// (SND-GRAPH-102, not text), and the campaign plan's code, which gets its mixed input as one JSON string.
/// </summary>
public sealed class StockWorkflowTemplatesWalkTests
{
    private static readonly string _dir = Path.Combine(FindRepoRoot(), "templates", "workflows", "stock");

    [Fact, Trait("Lane", "unit")]
    public void A_node_that_fails_and_continues_is_never_read_by_a_later_node()
    {
        foreach (var (name, spec) in Templates())
        {
            var nodes = spec["nodes"]!.AsArray().Select(static n => n!.AsObject()).ToList();
            foreach (var continued in nodes.Where(static n => string.Equals(n["onFailure"]?.GetValue<string>(), "continue", StringComparison.Ordinal)))
            {
                var id = continued["id"]!.GetValue<string>();
                var readers = nodes
                    .Where(n => n["config"]!.ToJsonString().Contains("{{" + id + ".", StringComparison.Ordinal) || n["config"]!.ToJsonString().Contains("{{" + id + "}}", StringComparison.Ordinal))
                    .Select(static n => n["id"]!.GetValue<string>())
                    .ToList();
                Assert.True(readers.Count == 0, $"{name}: '{id}' has onFailure: continue but {string.Join(", ", readers)} read it; a failed '{id}' fails them with SND-GRAPH-131 (use skip-item in a loop, or stop)");
            }
        }
    }

    [Fact, Trait("Lane", "unit")]
    public void A_run_skill_input_is_never_a_bare_reference_to_a_number()
    {
        foreach (var (name, spec) in Templates())
        {
            foreach (var node in spec["nodes"]!.AsArray().Select(static n => n!.AsObject()).Where(static n => string.Equals(n["type"]!.GetValue<string>(), "run_skill", StringComparison.Ordinal)))
            {
                foreach (var (key, value) in node["config"]!["inputs"]?.AsObject() ?? [])
                {
                    var text = value!.GetValue<string>();
                    var bare = text.StartsWith("{{", StringComparison.Ordinal) && text.EndsWith(".number}}", StringComparison.Ordinal) && text.IndexOf("{{", 2, StringComparison.Ordinal) < 0;
                    Assert.False(bare, $"{name}: node '{node["id"]}' input '{key}' is {text}, which resolves to a number, and run_skill takes text only (SND-GRAPH-102)");
                }
            }
        }
    }

    [Fact, Trait("Lane", "integration")]
    public void The_campaign_plan_reads_its_input_as_the_engine_passes_it_and_holds_an_overlapping_slice()
    {
        var plan = Templates().Single(static t => t.Name == "campaign-coordinator-v1.yaml").Spec["nodes"]!.AsArray()
            .Select(static n => n!.AsObject())
            .Single(static n => string.Equals(n["id"]!.GetValue<string>(), "plan", StringComparison.Ordinal))["config"]!;
        var rendered = plan["input"]!.GetValue<string>()
            .Replace("{{trigger.payload}}", """{"repo":"app","maxActiveAgents":3,"maxOpenPrs":5,"manifest":[{"id":"s1","touches":["a.cs"]},{"id":"s2","touches":["a.cs"]},{"id":"s3","touches":["b.cs"]}]}""", StringComparison.Ordinal)
            .Replace("{{count.openPrs}}", "1", StringComparison.Ordinal)
            .Replace("{{count.activeAgents}}", "0", StringComparison.Ordinal)
            .Replace("{{count.activePaths}}", """["c.cs"]""", StringComparison.Ordinal);

        // the engine hands a text input on as a JSON string (CodeBlock: config["input"].ToJsonString())
        var run = InProcessCodePort.Execute(plan["code"]!.GetValue<string>(), JsonValue.Create(rendered).ToJsonString(), TestContext.Current.CancellationToken);

        Assert.True(run.IsSuccess, run.IsError ? run.Error.ToString() : string.Empty);
        var result = JsonNode.Parse(run.Value)!.AsObject();
        Assert.Equal(3, result["slots"]!.GetValue<int>());
        Assert.Equal("s1,s3", string.Join(',', result["dispatch"]!.AsArray().Select(static s => s!["id"]!.GetValue<string>())));
        Assert.Equal("s2", result["held"]!.AsArray().Single()!["id"]!.GetValue<string>());
        Assert.Equal(1, result["remaining"]!.GetValue<int>());
    }

    private static IEnumerable<(string Name, JsonObject Spec)> Templates()
    {
        var yaml = new YamlToJsonConverter();
        var files = Directory.EnumerateFiles(_dir, "*.yaml").Order(StringComparer.Ordinal).ToList();
        Assert.NotEmpty(files);
        foreach (var path in files)
        {
            var json = yaml.Convert(File.ReadAllText(path));
            Assert.True(json.IsSuccess, Path.GetFileName(path));
            yield return (Path.GetFileName(path), JsonNode.Parse(json.Value)!.AsObject());
        }
    }

    private static string FindRepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (Directory.Exists(Path.Combine(dir.FullName, "templates", "workflows", "stock")))
            {
                return dir.FullName;
            }
        }

        throw new InvalidOperationException("Could not locate the repository root holding templates/workflows/stock");
    }
}
