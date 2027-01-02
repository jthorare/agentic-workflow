using Aw.Sindri.Client.Adapters;
using System.Text.Json.Nodes;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Infrastructure.Profile;
using Aw.Sindri.Testing.Workflow;
using Aw.Sindri.Tests.Graph.Blocks;
using Aw.Sindri.Tests.Library;

namespace Aw.Sindri.Tests.Boards;

public sealed class PrMergeTrainTemplateTests
{
    private readonly JsonObject _spec = Load();

    [Fact, Trait("Lane", "unit")]
    public void Only_the_owners_non_draft_pull_requests_reach_the_scoped_metadata_lookup()
    {
        Assert.Equal("queue", _spec["concurrency"]!.GetValue<string>());
        Assert.Equal(2_500_000, _spec["budget"]!["tokens"]!.GetValue<int>());
        var opened = Config("opened", "connection_event");
        Assert.Equal("github.pr.opened", opened["event"]!.GetValue<string>());
        Assert.Equal("github:default", opened["connection"]!.GetValue<string>());
        Assert.Equal("trigger.author == \"OWNER_LOGIN\" and trigger.draft == false", opened["filter"]!.GetValue<string>());
        Assert.Contains("github.pr.ready_for_review", _spec["description"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Equal("{{opened.repo}}", Config("repo_parts", "code")["input"]!.GetValue<string>());
        var pull = Config("pull_meta", "call_tool");
        Assert.Equal("github:default", pull["connection"]!.GetValue<string>());
        Assert.Equal("get_pull", pull["tool"]!.GetValue<string>());
        var args = pull["arguments"]!;
        Assert.Equal("{{repo_parts.result.owner}}", args["owner"]!.GetValue<string>());
        Assert.Equal("{{repo_parts.result.repo}}", args["repo"]!.GetValue<string>());
        Assert.Equal("{{opened.number}}", args["number"]!.GetValue<string>());
        Assert.Equal("{{pull_meta.result}}", Config("fork_check", "code")["input"]!.GetValue<string>());
        Assert.Equal("fork_check.result.sameRepo == true", Config("same_repo", "condition")["when"]!.GetValue<string>());
        _ = Assert.Single(Nodes(), static n => string.Equals(n["type"]!.GetValue<string>(), "call_tool", StringComparison.Ordinal));
        string[] allowed =
        [
            "connection_event", "code", "call_tool", "condition", "notify", "pr_wait", "pr_failed_checks", "board_card_wake", "run_skill",
        ];
        Assert.All(Nodes(), node => Assert.Contains(node["type"]!.GetValue<string>(), allowed, StringComparer.Ordinal));
    }

    [Fact, Trait("Lane", "integration")]
    public async Task The_guard_accepts_only_two_present_matching_repository_names()
    {
        var parts = await RunCode("repo_parts", "\"acme/app\"");
        Assert.Equal("acme", parts["owner"]!.GetValue<string>());
        Assert.Equal("app", parts["repo"]!.GetValue<string>());
        Assert.True(await Accepts("""{"head":{"repo":{"full_name":"acme/app"}},"base":{"repo":{"full_name":"acme/app"}}}"""));
        Assert.False(await Accepts("""{"head":{"repo":{"full_name":"fork/app"}},"base":{"repo":{"full_name":"acme/app"}}}"""));
        Assert.False(await Accepts("""{"head":{"repo":null},"base":{"repo":{"full_name":"acme/app"}}}"""));
        Assert.False(await Accepts("""{"head":{"repo":{}},"base":{"repo":{}}}"""));
        Assert.False(await Accepts("{}"));

        async Task<bool> Accepts(string json)
        {
            var decision = await RunCode("fork_check", json);
            var context = BlockFakes.Context(Config("same_repo", "condition"),
                new(StringComparer.Ordinal) { ["fork_check.result.sameRepo"] = decision["sameRepo"] });
            var branch = await new ConditionBlock().Execute(context, TestContext.Current.CancellationToken);
            Assert.True(branch.IsSuccess);
            return string.Equals("true", Assert.Single(branch.Value.Taken), StringComparison.Ordinal);
        }
    }

    [Fact, Trait("Lane", "unit")]
    public void The_guard_precedes_every_skill_and_a_clean_review_skips_both_fix_attempts()
    {
        Edges("opened", "repo_parts");
        Edges("repo_parts", "pull_meta");
        Edges("pull_meta", "fork_check");
        Edges("fork_check", "same_repo");
        Edges("same_repo", "true:wait_ci", "false:notify_refused");
        Edges("review", "pass:ready", "needsChanges:fix");
        Edges("fix", "done:wait_after_fix", "noChange:retry_fix");
        Edges("retry_fix", "done:wait_after_fix", "noChange:notify_no_change");
        foreach (var id in new[] { "review", "fix", "retry_fix" })
        {
            var skill = Config(id, "run_skill");
            Assert.Equal(string.Equals(id, "review", StringComparison.Ordinal) ? "review" : "address-review", skill["skill"]!.GetValue<string>());
            Assert.Equal("app", skill["repo"]!.GetValue<string>());
            Assert.Equal("2h", skill["timeout"]!.GetValue<string>());
            Assert.Equal("{{opened.url}}", skill["inputs"]!["pr"]!.GetValue<string>());
        }

        foreach (var id in new[] { "notify_refused", "notify_timeout", "notify_ci_red", "notify_post_fix_red", "notify_no_change", "ready", "ready_after_fix" })
        {
            _ = Config(id, "notify");
            Edges(id);
        }
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("wait_ci", "wake_ci", "ready")]
    [InlineData("wait_after_fix", "wake_fix", "ready_after_fix")]
    public void Only_open_passing_pulls_advance_and_each_failure_uses_the_waited_commit(string wait, string wake, string notice)
    {
        var config = Config(wait, "pr_wait");
        Assert.Equal("checks_done", config["until"]!.GetValue<string>());
        Assert.Equal(7200, config["timeoutSeconds"]!.GetValue<int>());
        Assert.Equal("{{opened.url}}", config["pr"]!.GetValue<string>());
        var card = Config(wake, "board_card_wake");
        Assert.Equal("checks", card["event"]!.GetValue<string>());
        Assert.Equal("{{opened.repo}}#{{opened.number}}", card["pr"]!.GetValue<string>());
        Assert.Equal("{{" + wait + ".headSha}}", card["headSha"]!.GetValue<string>());
        Edges(wake);
        Assert.Contains("{{" + wait + ".headSha}}", Config(notice, "notify")["body"]!.GetValue<string>(), StringComparison.Ordinal);

        Edges(wait, wait + "_open");
        Assert.Equal(wait + ".state == \"open\"", Config(wait + "_open", "condition")["when"]!.GetValue<string>());
        Edges(wait + "_open", "true:" + wait + "_timeout");
        Assert.Equal(wait + ".timedOut == true", Config(wait + "_timeout", "condition")["when"]!.GetValue<string>());
        Assert.Equal(wait + ".checks == \"passing\"", Config(wait + "_green", "condition")["when"]!.GetValue<string>());
        var timeout = string.Equals(wait, "wait_ci", StringComparison.Ordinal) ? "notify_timeout" : "notify_post_fix_red";
        Edges(wait + "_timeout", "false:" + wait + "_green", "true:" + wake, "true:" + timeout);
        if (string.Equals(wait, "wait_ci", StringComparison.Ordinal))
        {
            Edges("wait_ci_green", "true:review", "false:failures");
            Assert.Equal("{{opened.url}}", Config("failures", "pr_failed_checks")["pull"]!.GetValue<string>());
            Edges("failures", wake, "notify_ci_red");
        }
        else
        {
            Edges("wait_after_fix_green", "true:" + notice, "false:" + wake, "false:notify_post_fix_red");
        }
    }

    private async Task<JsonObject> RunCode(string id, string json)
    {
        var config = Config(id, "code");
        config["input"] = JsonNode.Parse(json);
        var result = await new CodeBlock(new InProcessCodePort()).Execute(BlockFakes.Context(config), TestContext.Current.CancellationToken);
        Assert.True(result.IsSuccess, result.IsError ? result.Error.ToString() : string.Empty);
        return result.Value.Outputs["result"]!.AsObject();
    }

    private IEnumerable<JsonObject> Nodes() => _spec["nodes"]!.AsArray().Select(static n => n!.AsObject());

    private JsonObject Config(string id, string type)
    {
        var node = Nodes().Single(n => string.Equals(n["id"]!.GetValue<string>(), id, StringComparison.Ordinal));
        Assert.Equal(type, node["type"]!.GetValue<string>());
        return node["config"]!.AsObject();
    }

    private void Edges(string from, params string[] expected)
    {
        var actual = _spec["edges"]!.AsArray().Select(static e => e!.AsObject())
            .Where(e => string.Equals(e["from"]!.GetValue<string>(), from, StringComparison.Ordinal))
            .Select(static e => (e["output"] is { } output ? output.GetValue<string>() + ":" : string.Empty) + e["to"]!.GetValue<string>());
        Assert.Equal(expected.Order(StringComparer.Ordinal), actual.Order(StringComparer.Ordinal));
    }

    private static JsonObject Load()
    {
        var path = Path.Combine(LibraryValidateTests.RepoRoot(), "templates", "workflows", "stock", "pr-merge-train-v1.yaml");
        var json = new YamlToJsonConverter().Convert(File.ReadAllText(path));
        Assert.True(json.IsSuccess, json.IsError ? json.Error.ToString() : string.Empty);
        return JsonNode.Parse(json.Value)!.AsObject();
    }
}
