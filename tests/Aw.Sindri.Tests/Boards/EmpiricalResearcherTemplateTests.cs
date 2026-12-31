using System.Text.Json.Nodes;
using Aw.Sindri.Infrastructure.Profile;
using Aw.Sindri.Testing.Workflow;

namespace Aw.Sindri.Tests.Boards;

/// <summary>
/// Structural and parser tests for `templates/workflows/stock/empirical-researcher-v1.yaml`:
/// verifies concurrency and token budget, JSON parsing in a `code` node, `not seen.facts` cooldown,
/// explicit `memory_write.fact`, human topic card title with `board_card_link` evidence,
/// placeholder IDs with no hardcoded personal board IDs, silent no-op on zero clusters, separated collector failure notification,
/// and zero push or draft PR paths.
/// </summary>
public sealed class EmpiricalResearcherTemplateTests
{
    private const string PlaceholderBoardId = "brd_00000000000000000000000000000000";
    private static readonly string _root = FindRepoRoot();
    private static readonly string _templatePath = Path.Combine(_root, "templates", "workflows", "stock", "empirical-researcher-v1.yaml");

    [Fact, Trait("Lane", "unit")]
    public void Template_declares_concurrency_budget_setup_docs_and_placeholder_ids_only()
    {
        var spec = LoadSpec();

        Assert.Equal("one-per-workflow", spec["concurrency"]!.GetValue<string>());
        Assert.Equal(1_500_000, spec["budget"]!["tokens"]!.GetValue<int>());

        var description = spec["description"]!.GetValue<string>();
        Assert.Contains("sindri memory create empirical-research", description, StringComparison.Ordinal);
        Assert.Contains("REPO_PATH", description, StringComparison.Ordinal);
        Assert.Contains("TOOLKIT_DIR", description, StringComparison.Ordinal);
        Assert.Contains("REPO_SLUG", description, StringComparison.Ordinal);
        Assert.Contains(PlaceholderBoardId, description, StringComparison.Ordinal);
        Assert.Contains("sindri wf", description, StringComparison.Ordinal);

        var rawYaml = File.ReadAllText(_templatePath);
        Assert.DoesNotContain("brd_01a2c8f964fe76b885365a393c92a783", rawYaml, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void Collector_routes_failure_separately_and_zero_clusters_exits_silently()
    {
        var spec = LoadSpec();
        var nodes = NodesById(spec);
        var edges = EdgesOf(spec);

        var collect = nodes["collect"];
        Assert.Equal("command_gate", collect["type"]!.GetValue<string>());
        Assert.Equal("low", collect["config"]!["risk"]!.GetValue<string>());
        Assert.Equal("REPO_PATH", collect["config"]!["cwd"]!.GetValue<string>());
        Assert.True(HasEdge(edges, "collect", "has_cluster", "succeeded"));
        Assert.True(HasEdge(edges, "collect", "notify_collector_failed", "failed"));

        var gate = nodes["has_cluster"];
        Assert.Equal("invariant_gate", gate["type"]!.GetValue<string>());
        Assert.Equal("{{collect.stdout}}", gate["config"]!["input"]!.GetValue<string>());
        Assert.Contains("clusterCount >= 1", gate["config"]!["assertions"]!.AsArray().Select(static a => a!.GetValue<string>()), StringComparer.Ordinal);
        Assert.False(HasOutputEdge(edges, "has_cluster", "fail"));
    }

    [Fact, Trait("Lane", "unit")]
    public void Code_node_parses_stdout_for_cooldown_memory_and_skill_never_pushes()
    {
        var spec = LoadSpec();
        var nodes = NodesById(spec);
        var edges = EdgesOf(spec);

        var parse = nodes["parse"];
        Assert.Equal("code", parse["type"]!.GetValue<string>());
        Assert.Equal("{{collect.stdout}}", parse["config"]!["input"]!.GetValue<string>());

        var seen = nodes["seen"];
        Assert.Equal("memory_search", seen["type"]!.GetValue<string>());
        Assert.Equal("empirical-research", seen["config"]!["memory"]!.GetValue<string>());
        Assert.Equal("{{parse.result.topClusterId}}", seen["config"]!["query"]!.GetValue<string>());
        Assert.Equal("strict", seen["config"]!["level"]!.GetValue<string>());

        var isNovel = nodes["is_novel"];
        Assert.Equal("condition", isNovel["type"]!.GetValue<string>());
        Assert.Equal("not seen.facts", isNovel["config"]!["when"]!.GetValue<string>());
        Assert.True(HasEdge(edges, "is_novel", "research", "true"));
        Assert.False(HasOutputEdge(edges, "is_novel", "false"));

        var research = nodes["research"];
        Assert.Equal("run_skill", research["type"]!.GetValue<string>());
        Assert.Equal("empirical-research", research["config"]!["skill"]!.GetValue<string>());
        Assert.Equal("{{collect.stdout}}", research["config"]!["inputs"]!["cluster"]!.GetValue<string>());
        Assert.DoesNotContain(nodes.Values, static n => string.Equals(n["type"]!.GetValue<string>(), "open_draft_pr", StringComparison.Ordinal));
        Assert.DoesNotContain(nodes.Values, static n => n["config"]!["allowPush"]?.GetValue<bool>() == true);

        var blockYaml = File.ReadAllText(Path.Combine(_root, "skills", "empirical-research", "block.yaml"));
        Assert.Contains("pushes: false", blockYaml, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void Card_upsert_uses_human_topic_title_evidence_link_and_explicit_memory_fact()
    {
        var nodes = NodesById(LoadSpec());

        var card = nodes["card"];
        Assert.Equal("board_card_upsert", card["type"]!.GetValue<string>());
        Assert.Equal(PlaceholderBoardId, card["config"]!["board"]!.GetValue<string>());
        Assert.Equal("research-{{research.clusterId}}", card["config"]!["localKey"]!.GetValue<string>());
        Assert.Equal("Research: {{parse.result.topTopic}} ({{research.actionKind}})", card["config"]!["title"]!.GetValue<string>());

        var link = nodes["link_proposal"];
        Assert.Equal("board_card_link", link["type"]!.GetValue<string>());
        Assert.Equal("{{card.cardId}}", link["config"]!["cardId"]!.GetValue<string>());
        Assert.Equal("evidence", link["config"]!["kind"]!.GetValue<string>());
        Assert.Equal("{{research.proposalPath}}", link["config"]!["reference"]!.GetValue<string>());

        var remember = nodes["remember"];
        Assert.Equal("memory_write", remember["type"]!.GetValue<string>());
        Assert.Equal("empirical-research", remember["config"]!["memory"]!.GetValue<string>());
        var fact = remember["config"]!["fact"]!.GetValue<string>();
        Assert.Contains("{{research.clusterId}}", fact, StringComparison.Ordinal);
        Assert.Contains("{{research.proposalPath}}", fact, StringComparison.Ordinal);
        Assert.Equal("30d", remember["config"]!["expires"]!.GetValue<string>());
    }

    [Fact, Trait("Lane", "integration")]
    public void Parse_code_extracts_top_cluster_fields_and_rejects_malformed_payloads()
    {
        var parseCode = NodesById(LoadSpec())["parse"]["config"]!["code"]!.GetValue<string>();

        const string collectorStdout = """{"clusterCount":2,"topClusterId":"c7a1f3e2","topTopic":"SQLite WAL\n  busy timeout reverts","topCluster":{"clusterId":"c7a1f3e2","topic":"SQLite WAL busy timeout reverts"}}""";
        var ok = InProcessCodePort.Execute(parseCode, JsonValue.Create(collectorStdout).ToJsonString(), TestContext.Current.CancellationToken);

        Assert.True(ok.IsSuccess, ok.IsError ? ok.Error.ToString() : string.Empty);
        var parsed = JsonNode.Parse(ok.Value)!.AsObject();
        Assert.Equal("c7a1f3e2", parsed["topClusterId"]!.GetValue<string>());
        Assert.Equal("SQLite WAL busy timeout reverts", parsed["topTopic"]!.GetValue<string>());
        Assert.Equal(2, parsed["clusterCount"]!.GetValue<int>());

        const string nestedOnly = """{"clusterCount":1,"topCluster":{"clusterId":"f9e8d7c6","topic":"Repeated review drift"}}""";
        var fallback = InProcessCodePort.Execute(parseCode, JsonValue.Create(nestedOnly).ToJsonString(), TestContext.Current.CancellationToken);
        Assert.True(fallback.IsSuccess, fallback.IsError ? fallback.Error.ToString() : string.Empty);
        var fallbackObj = JsonNode.Parse(fallback.Value)!.AsObject();
        Assert.Equal("f9e8d7c6", fallbackObj["topClusterId"]!.GetValue<string>());
        Assert.Equal("Repeated review drift", fallbackObj["topTopic"]!.GetValue<string>());

        foreach (var bad in new[] { """{"clusterCount":0}""", "\"not-json\"", "null" })
        {
            var err = InProcessCodePort.Execute(parseCode, bad, TestContext.Current.CancellationToken);
            Assert.True(err.IsError, $"expected malformed payload {bad} to fail parse");
        }
    }

    private static JsonObject LoadSpec()
    {
        var converted = new YamlToJsonConverter().Convert(File.ReadAllText(_templatePath));
        Assert.True(converted.IsSuccess, converted.IsError ? converted.Error.ToString() : string.Empty);
        return JsonNode.Parse(converted.Value)!.AsObject();
    }

    private static Dictionary<string, JsonObject> NodesById(JsonObject spec) =>
        spec["nodes"]!.AsArray()
            .Select(static n => n!.AsObject())
            .ToDictionary(static n => n["id"]!.GetValue<string>(), StringComparer.Ordinal);

    private static List<JsonObject> EdgesOf(JsonObject spec) =>
        [.. spec["edges"]!.AsArray().Select(static e => e!.AsObject())];

    private static bool HasEdge(List<JsonObject> edges, string from, string to, string output) =>
        edges.Exists(e =>
            string.Equals(e["from"]!.GetValue<string>(), from, StringComparison.Ordinal)
            && string.Equals(e["to"]!.GetValue<string>(), to, StringComparison.Ordinal)
            && string.Equals(e["output"]?.GetValue<string>(), output, StringComparison.Ordinal));

    private static bool HasOutputEdge(List<JsonObject> edges, string from, string output) =>
        edges.Exists(e =>
            string.Equals(e["from"]!.GetValue<string>(), from, StringComparison.Ordinal)
            && string.Equals(e["output"]?.GetValue<string>(), output, StringComparison.Ordinal));

    private static string FindRepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (Directory.Exists(Path.Combine(dir.FullName, "templates", "workflows", "stock"))
                && Directory.Exists(Path.Combine(dir.FullName, "skills")))
            {
                return dir.FullName;
            }
        }

        throw new InvalidOperationException("Could not locate repository root containing templates/workflows/stock and skills");
    }
}
