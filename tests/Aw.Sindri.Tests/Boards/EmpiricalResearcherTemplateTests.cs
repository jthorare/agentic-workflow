using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Aw.Sindri.Infrastructure.Profile;
using Aw.Sindri.Testing.Workflow;
using Aw.Sindri.Tests.Library;

namespace Aw.Sindri.Tests.Boards;

/// <summary>
/// Structural and parser tests for `templates/workflows/stock/empirical-researcher-v1.yaml`:
/// verifies concurrency and token budget, parse-before-gate stdout validation, exact repo-scoped memory
/// check ahead of `only_new` cooldown, cooldown recording on proposed/duplicate/clean outcomes,
/// deterministic `parse.result.topClusterId` usage, placeholder-only board IDs, and zero push paths.
/// </summary>
public sealed partial class EmpiricalResearcherTemplateTests
{
    private const string PlaceholderBoardId = "brd_00000000000000000000000000000000";
    private static readonly string _root = LibraryValidateTests.RepoRoot();
    private static readonly string _templatePath = Path.Combine(_root, "templates", "workflows", "stock", "empirical-researcher-v1.yaml");

    [GeneratedRegex("brd_[0-9a-fA-F]+", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex BoardIdPattern { get; }

    [GeneratedRegex("^REPO_SLUG:[^:]+:[0-9]+$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex CooldownKeyPattern { get; }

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
        var boardIds = BoardIdPattern.Matches(rawYaml).Select(static m => m.Value).ToList();
        Assert.NotEmpty(boardIds);
        Assert.All(boardIds, static id => Assert.Equal(PlaceholderBoardId, id));
        Assert.DoesNotContain("research.clusterId", rawYaml, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void Collector_parses_before_gating_and_zero_clusters_exits_silently()
    {
        var spec = LoadSpec();
        var nodes = NodesById(spec);
        var edges = EdgesOf(spec);

        var collect = nodes["collect"];
        Assert.Equal("command_gate", collect["type"]!.GetValue<string>());
        Assert.Equal("low", collect["config"]!["risk"]!.GetValue<string>());
        Assert.Equal("REPO_PATH", collect["config"]!["cwd"]!.GetValue<string>());
        Assert.True(HasEdge(edges, "collect", "parse", "succeeded"));
        Assert.True(HasEdge(edges, "collect", "notify_collector_failed", "failed"));

        var parse = nodes["parse"];
        Assert.Equal("code", parse["type"]!.GetValue<string>());
        Assert.Equal("{{collect.stdout}}", parse["config"]!["input"]!.GetValue<string>());
        Assert.True(HasEdge(edges, "parse", "has_cluster", output: null));

        var gate = nodes["has_cluster"];
        Assert.Equal("invariant_gate", gate["type"]!.GetValue<string>());
        Assert.Equal("{{parse.result}}", gate["config"]!["input"]!.GetValue<string>());
        Assert.Contains("clusterCount >= 1", gate["config"]!["assertions"]!.AsArray().Select(static a => a!.GetValue<string>()), StringComparer.Ordinal);
        Assert.True(HasEdge(edges, "has_cluster", "seen", "pass"));
        Assert.False(HasOutputEdge(edges, "has_cluster", "fail"));
    }

    [Fact, Trait("Lane", "unit")]
    public void Cooldown_checks_exact_memory_before_only_new_and_skill_never_pushes()
    {
        var spec = LoadSpec();
        var nodes = NodesById(spec);
        var edges = EdgesOf(spec);

        var seen = nodes["seen"];
        Assert.Equal("memory_search", seen["type"]!.GetValue<string>());
        Assert.Equal("empirical-research", seen["config"]!["memory"]!.GetValue<string>());
        Assert.Equal("{{parse.result.topClusterId}}", seen["config"]!["query"]!.GetValue<string>());
        Assert.Equal("strict", seen["config"]!["level"]!.GetValue<string>());

        Assert.Equal("code", nodes["check_seen"]["type"]!.GetValue<string>());
        Assert.Equal("check_seen.result.seenInMemory == false", nodes["not_in_memory"]["config"]!["when"]!.GetValue<string>());
        Assert.True(HasEdge(edges, "not_in_memory", "dedup", "true"));
        Assert.False(HasOutputEdge(edges, "not_in_memory", "false"));

        Assert.Equal("only_new", nodes["dedup"]["type"]!.GetValue<string>());
        Assert.Equal("{{parse.result.cooldownItems}}", nodes["dedup"]["config"]!["items"]!.GetValue<string>());
        Assert.Equal("dedup.count > 0", nodes["is_novel"]["config"]!["when"]!.GetValue<string>());
        Assert.True(HasEdge(edges, "is_novel", "research", "true"));
        Assert.False(HasOutputEdge(edges, "is_novel", "false"));

        var research = nodes["research"];
        Assert.Equal("run_skill", research["type"]!.GetValue<string>());
        Assert.Equal("empirical-research", research["config"]!["skill"]!.GetValue<string>());
        Assert.DoesNotContain(nodes.Values, static n => string.Equals(n["type"]!.GetValue<string>(), "open_draft_pr", StringComparison.Ordinal));
        Assert.DoesNotContain(nodes.Values, static n => n["config"]!["allowPush"]?.GetValue<bool>() == true);
        Assert.Contains("pushes: false", File.ReadAllText(Path.Combine(_root, "skills", "empirical-research", "block.yaml")), StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void Proposed_and_dismissed_outcomes_use_parsed_cluster_id_and_record_cooldown()
    {
        var spec = LoadSpec();
        var nodes = NodesById(spec);
        var edges = EdgesOf(spec);

        var card = nodes["card"];
        Assert.Equal("board_card_upsert", card["type"]!.GetValue<string>());
        Assert.Equal(PlaceholderBoardId, card["config"]!["board"]!.GetValue<string>());
        Assert.Equal("research-REPO_SLUG-{{parse.result.topClusterId}}", card["config"]!["localKey"]!.GetValue<string>());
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
        Assert.Contains("REPO_SLUG:{{parse.result.topClusterId}}", fact, StringComparison.Ordinal);
        Assert.Contains("{{research.proposalPath}}", fact, StringComparison.Ordinal);
        Assert.Equal("30d", remember["config"]!["expires"]!.GetValue<string>());

        Assert.Contains("{{parse.result.topClusterId}}", nodes["notify_proposed"]["config"]!["body"]!.GetValue<string>(), StringComparison.Ordinal);

        var dismissed = nodes["remember_dismissed"];
        Assert.Equal("REPO_SLUG:{{parse.result.topClusterId}} ({{parse.result.topTopic}}): {{research.outcome}}", dismissed["config"]!["fact"]!.GetValue<string>());
        Assert.Equal("30d", dismissed["config"]!["expires"]!.GetValue<string>());
        Assert.True(HasEdge(edges, "research", "remember_dismissed", "duplicate"));
        Assert.True(HasEdge(edges, "research", "remember_dismissed", "clean"));
        Assert.DoesNotContain(edges, static e => string.Equals(e["from"]!.GetValue<string>(), "remember_dismissed", StringComparison.Ordinal));
    }

    [Fact, Trait("Lane", "integration")]
    public void Parse_and_check_seen_handle_collector_payloads_and_exact_repo_scoping()
    {
        var nodes = NodesById(LoadSpec());
        var parseCode = nodes["parse"]["config"]!["code"]!.GetValue<string>();
        var checkCode = nodes["check_seen"]["config"]!["code"]!.GetValue<string>();

        const string zeroPayload = """{"scannedSources":["git","reviews"],"workflowSource":"skipped","windowDays":14,"minScore":3,"clusterCount":0,"topClusterId":null,"topTopic":null,"topCluster":null,"clusters":[]}""";
        var zero = RunCode(parseCode, JsonValue.Create(zeroPayload).ToJsonString());
        Assert.Equal(0, zero["clusterCount"]!.GetValue<int>());
        Assert.Empty(zero["cooldownItems"]!.AsArray());

        const string collectorStdout = """{"scannedSources":["git","reviews"],"workflowSource":"views.db","windowDays":14,"minScore":3,"clusterCount":2,"topClusterId":"c7a1f3e2","topTopic":"SQLite WAL\n  busy timeout reverts","topCluster":{"clusterId":"c7a1f3e2","topic":"SQLite WAL busy timeout reverts"},"clusters":[]}""";
        var ok = RunCode(parseCode, JsonValue.Create(collectorStdout).ToJsonString());
        Assert.Equal("c7a1f3e2", ok["topClusterId"]!.GetValue<string>());
        Assert.Equal("SQLite WAL busy timeout reverts", ok["topTopic"]!.GetValue<string>());
        Assert.Matches(CooldownKeyPattern, Assert.Single(ok["cooldownItems"]!.AsArray())!["key"]!.GetValue<string>());

        var hit = RunCode(checkCode, JsonValue.Create("""{"key":"acme-api:c7a1f3e2","facts":["acme-api:c7a1f3e2 (SQLite): lint -> /p.md"]}""").ToJsonString());
        Assert.True(hit["seenInMemory"]!.GetValue<bool>());

        var otherRepo = RunCode(checkCode, JsonValue.Create("""{"key":"acme-web:c7a1f3e2","facts":["acme-api:c7a1f3e2 (SQLite): lint -> /p.md"]}""").ToJsonString());
        Assert.False(otherRepo["seenInMemory"]!.GetValue<bool>());

        var otherCluster = RunCode(checkCode, JsonValue.Create("""{"key":"acme-api:9b4e10aa","facts":["acme-api:c7a1f3e2 (SQLite): lint -> /p.md"]}""").ToJsonString());
        Assert.False(otherCluster["seenInMemory"]!.GetValue<bool>());
    }

    [Fact, Trait("Lane", "integration")]
    public void Parse_code_rejects_truncated_non_json_and_schema_invalid_payloads()
    {
        var parseCode = NodesById(LoadSpec())["parse"]["config"]!["code"]!.GetValue<string>();

        string[] badInputs =
        [
            JsonValue.Create("""(cut) {"clusterCount":1,"topClusterId":"c7a1f3e2"}""").ToJsonString(),
            JsonValue.Create("not-json").ToJsonString(),
            JsonValue.Create("[]").ToJsonString(),
            "null",
            JsonValue.Create("""{"clusters":[]}""").ToJsonString(),
            JsonValue.Create("""{"clusterCount":"1","topClusterId":"c7a1f3e2"}""").ToJsonString(),
            JsonValue.Create("""{"clusterCount":1.5,"topClusterId":"c7a1f3e2"}""").ToJsonString(),
            JsonValue.Create("""{"clusterCount":-1}""").ToJsonString(),
            JsonValue.Create("""{"clusterCount":1}""").ToJsonString(),
            JsonValue.Create("""{"clusterCount":1,"topClusterId":"   "}""").ToJsonString(),
        ];

        foreach (var bad in badInputs)
        {
            var err = InProcessCodePort.Execute(parseCode, bad, TestContext.Current.CancellationToken);
            Assert.True(err.IsError, $"expected malformed payload {bad} to fail parse");
        }
    }

    private static JsonObject RunCode(string code, string jsonInput)
    {
        var result = InProcessCodePort.Execute(code, jsonInput, TestContext.Current.CancellationToken);
        Assert.True(result.IsSuccess, result.IsError ? result.Error.ToString() : string.Empty);
        return JsonNode.Parse(result.Value)!.AsObject();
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

    private static bool HasEdge(List<JsonObject> edges, string from, string to, string? output) =>
        edges.Exists(e =>
            string.Equals(e["from"]!.GetValue<string>(), from, StringComparison.Ordinal)
            && string.Equals(e["to"]!.GetValue<string>(), to, StringComparison.Ordinal)
            && string.Equals(e["output"]?.GetValue<string>(), output, StringComparison.Ordinal));

    private static bool HasOutputEdge(List<JsonObject> edges, string from, string output) =>
        edges.Exists(e =>
            string.Equals(e["from"]!.GetValue<string>(), from, StringComparison.Ordinal)
            && string.Equals(e["output"]?.GetValue<string>(), output, StringComparison.Ordinal));
}
