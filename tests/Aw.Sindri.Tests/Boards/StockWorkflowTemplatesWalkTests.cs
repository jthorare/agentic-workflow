using Aw.Sindri.Client.Adapters;
using System.Text.Json.Nodes;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Infrastructure.Profile;
using Aw.Sindri.Testing.Workflow;
using Aw.Sindri.Tests.Graph.Blocks;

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

    [Fact, Trait("Lane", "integration")]
    public void The_main_health_watch_parser_ignores_in_progress_runs_and_formats_a_deduplicated_red_card()
    {
        var parseCode = MainHealthWatchParseCode();

        const string onlyInProgress = """{"total_count":2,"workflow_runs":[{"id":101,"workflow_id":1,"name":"CI","head_sha":"bbb22229999","status":"in_progress","conclusion":null,"html_url":"https://github.com/acme/app/actions/runs/101","repository":{"full_name":"acme/app"}},{"id":100,"workflow_id":2,"name":"Docs","head_sha":"bbb22229999","status":"queued","conclusion":null,"html_url":"https://github.com/acme/app/actions/runs/100","repository":{"full_name":"acme/app"}}]}""";
        var noneCompleted = RunCode(parseCode, onlyInProgress);
        Assert.False(noneCompleted["hasCompletedRun"]!.GetValue<bool>());
        Assert.False(noneCompleted["isRed"]!.GetValue<bool>());
        Assert.False(noneCompleted["isGreen"]!.GetValue<bool>());
        Assert.Equal(string.Empty, noneCompleted["redTag"]!.GetValue<string>());

        const string redWithNewerInProgress = """{"total_count":3,"workflow_runs":[{"id":203,"workflow_id":1,"name":"CI","head_sha":"ccc33339999","status":"in_progress","conclusion":null,"html_url":"https://github.com/acme/app/actions/runs/203","repository":{"full_name":"acme/app"}},{"id":202,"workflow_id":1,"name":"CI\nBuild","head_sha":"aaa11119999","status":"completed","conclusion":"failure","run_attempt":2,"html_url":"https://github.com/acme/app/actions/runs/202","repository":{"full_name":"acme/app"}},{"id":201,"workflow_id":2,"name":"Docs","head_sha":"aaa11119999","status":"completed","conclusion":"timed_out","run_attempt":1,"html_url":"https://github.com/acme/app/actions/runs/201","repository":{"full_name":"acme/app"}}]}""";
        var red = RunCode(parseCode, redWithNewerInProgress);
        Assert.True(red["isRed"]!.GetValue<bool>());
        Assert.False(red["isGreen"]!.GetValue<bool>());
        Assert.Equal("aaa1111", red["shortSha"]!.GetValue<string>());
        Assert.Equal("main-ci-red:acme/app:aaa1111", red["localKey"]!.GetValue<string>());
        Assert.Equal("main-ci-red-active:acme/app:main", red["redTag"]!.GetValue<string>());
        Assert.Equal("main-ci-red:acme/app:aaa1111|CI Build=failure#202:2,Docs=timed_out#201:1", red["alertKey"]!.GetValue<string>());
        Assert.Equal(2, red["failedCount"]!.GetValue<int>());
        var title = red["cardTitle"]!.GetValue<string>();
        Assert.Equal("Main CI red on aaa1111: CI Build, Docs (2 failed)", title);
        Assert.DoesNotContain('\n', title);
        Assert.DoesNotContain('{', title);

        const string newFailingRunOnSameSha = """{"total_count":1,"workflow_runs":[{"id":299,"workflow_id":1,"name":"CI\nBuild","head_sha":"aaa11119999","status":"completed","conclusion":"failure","run_attempt":1,"html_url":"https://github.com/acme/app/actions/runs/299","repository":{"full_name":"acme/app"}}]}""";
        var reFailed = RunCode(parseCode, newFailingRunOnSameSha);
        Assert.Equal("main-ci-red:acme/app:aaa1111|CI Build=failure#299:1", reFailed["alertKey"]!.GetValue<string>());
        Assert.NotEqual(red["alertKey"]!.GetValue<string>(), reFailed["alertKey"]!.GetValue<string>(), StringComparer.Ordinal);
    }

    [Fact, Trait("Lane", "integration")]
    public void The_main_health_watch_parser_marks_green_after_rerun_and_holds_recovery_while_sibling_runs()
    {
        var parseCode = MainHealthWatchParseCode();

        const string rerunPassedOnSameSha = """{"total_count":2,"workflow_runs":[{"id":302,"workflow_id":1,"name":"CI","head_sha":"ddd44449999","status":"completed","conclusion":"success","html_url":"https://github.com/acme/app/actions/runs/302","repository":{"full_name":"acme/app"}},{"id":301,"workflow_id":1,"name":"CI","head_sha":"ddd44449999","status":"completed","conclusion":"failure","html_url":"https://github.com/acme/app/actions/runs/301","repository":{"full_name":"acme/app"}}]}""";
        var recovered = RunCode(parseCode, rerunPassedOnSameSha);
        Assert.False(recovered["isRed"]!.GetValue<bool>());
        Assert.True(recovered["isGreen"]!.GetValue<bool>());
        Assert.Equal("ddd4444", recovered["shortSha"]!.GetValue<string>());

        const string partialGreenWhileOtherWorkflowRuns = """{"total_count":2,"workflow_runs":[{"id":402,"workflow_id":2,"name":"Tests","head_sha":"eee55559999","status":"in_progress","conclusion":null,"html_url":"https://github.com/acme/app/actions/runs/402","repository":{"full_name":"acme/app"}},{"id":401,"workflow_id":1,"name":"Lint","head_sha":"eee55559999","status":"completed","conclusion":"success","html_url":"https://github.com/acme/app/actions/runs/401","repository":{"full_name":"acme/app"}}]}""";
        var pending = RunCode(parseCode, partialGreenWhileOtherWorkflowRuns);
        Assert.False(pending["isRed"]!.GetValue<bool>());
        Assert.False(pending["isGreen"]!.GetValue<bool>());
        Assert.Equal("pending", pending["state"]!.GetValue<string>());

        const string cancelledSiblingOnLatest = """{"total_count":2,"workflow_runs":[{"id":502,"workflow_id":1,"name":"Main build","head_sha":"fff66669999","status":"completed","conclusion":"success","html_url":"https://github.com/acme/app/actions/runs/502","repository":{"full_name":"acme/app"}},{"id":501,"workflow_id":2,"name":"CI","head_sha":"fff66669999","status":"completed","conclusion":"cancelled","html_url":"https://github.com/acme/app/actions/runs/501","repository":{"full_name":"acme/app"}}]}""";
        var cancelledSibling = RunCode(parseCode, cancelledSiblingOnLatest);
        Assert.False(cancelledSibling["isRed"]!.GetValue<bool>());
        Assert.False(cancelledSibling["isGreen"]!.GetValue<bool>());
        Assert.Equal("pending", cancelledSibling["state"]!.GetValue<string>());

        const string rerunAfterCancelledPasses = """{"total_count":3,"workflow_runs":[{"id":503,"workflow_id":2,"name":"CI","head_sha":"fff66669999","status":"completed","conclusion":"success","html_url":"https://github.com/acme/app/actions/runs/503","repository":{"full_name":"acme/app"}},{"id":502,"workflow_id":1,"name":"Main build","head_sha":"fff66669999","status":"completed","conclusion":"success","html_url":"https://github.com/acme/app/actions/runs/502","repository":{"full_name":"acme/app"}},{"id":501,"workflow_id":2,"name":"CI","head_sha":"fff66669999","status":"completed","conclusion":"cancelled","html_url":"https://github.com/acme/app/actions/runs/501","repository":{"full_name":"acme/app"}}]}""";
        var rerunGreen = RunCode(parseCode, rerunAfterCancelledPasses);
        Assert.False(rerunGreen["isRed"]!.GetValue<bool>());
        Assert.True(rerunGreen["isGreen"]!.GetValue<bool>());
    }

    [Fact, Trait("Lane", "integration")]
    public void The_main_health_watch_parser_holds_stale_null_and_shadowed_skipped_runs_and_reports_a_passing_workflow()
    {
        var parseCode = MainHealthWatchParseCode();

        const string staleSibling = """{"total_count":2,"workflow_runs":[{"id":602,"workflow_id":1,"name":"Main build","head_sha":"11122229999","status":"completed","conclusion":"success","html_url":"https://github.com/acme/app/actions/runs/602","repository":{"full_name":"acme/app"}},{"id":601,"workflow_id":2,"name":"CI","head_sha":"11122229999","status":"completed","conclusion":"stale","html_url":"https://github.com/acme/app/actions/runs/601","repository":{"full_name":"acme/app"}}]}""";
        var stale = RunCode(parseCode, staleSibling);
        Assert.False(stale["isGreen"]!.GetValue<bool>());
        Assert.Equal("pending", stale["state"]!.GetValue<string>());

        const string nullSibling = """{"total_count":2,"workflow_runs":[{"id":604,"workflow_id":1,"name":"Main build","head_sha":"22233339999","status":"completed","conclusion":"success","html_url":"https://github.com/acme/app/actions/runs/604","repository":{"full_name":"acme/app"}},{"id":603,"workflow_id":2,"name":"CI","head_sha":"22233339999","status":"completed","conclusion":null,"html_url":"https://github.com/acme/app/actions/runs/603","repository":{"full_name":"acme/app"}}]}""";
        var nullConclusion = RunCode(parseCode, nullSibling);
        Assert.False(nullConclusion["isGreen"]!.GetValue<bool>());
        Assert.Equal("pending", nullConclusion["state"]!.GetValue<string>());

        const string shadowedSkippedWithSibling = """{"total_count":3,"workflow_runs":[{"id":502,"workflow_id":2,"name":"CI","head_sha":"33344449999","head_branch":"release/2","status":"completed","conclusion":"skipped","html_url":"https://github.com/acme/app/actions/runs/502","repository":{"full_name":"acme/app"}},{"id":501,"workflow_id":2,"name":"CI","head_sha":"33344449999","head_branch":"release/2","status":"completed","conclusion":"failure","html_url":"https://github.com/acme/app/actions/runs/501","repository":{"full_name":"acme/app"}},{"id":500,"workflow_id":1,"name":"Main build","head_sha":"33344449999","head_branch":"release/2","status":"completed","conclusion":"success","html_url":"https://github.com/acme/app/actions/runs/500","repository":{"full_name":"acme/app"}}]}""";
        var shadowedSkipped = RunCode(parseCode, shadowedSkippedWithSibling);
        Assert.Equal("red", shadowedSkipped["state"]!.GetValue<string>());
        Assert.True(shadowedSkipped["isRed"]!.GetValue<bool>());
        Assert.False(shadowedSkipped["isGreen"]!.GetValue<bool>());
        Assert.Equal("main-ci-red-active:acme/app:release/2", shadowedSkipped["redTag"]!.GetValue<string>());

        const string shadowedNeutralWithSibling = """{"total_count":3,"workflow_runs":[{"id":505,"workflow_id":2,"name":"CI","head_sha":"33344449999","head_branch":"main","status":"completed","conclusion":"neutral","html_url":"https://github.com/acme/app/actions/runs/505","repository":{"full_name":"acme/app"}},{"id":504,"workflow_id":2,"name":"CI","head_sha":"33344449999","head_branch":"main","status":"completed","conclusion":"failure","html_url":"https://github.com/acme/app/actions/runs/504","repository":{"full_name":"acme/app"}},{"id":503,"workflow_id":1,"name":"Main build","head_sha":"33344449999","head_branch":"main","status":"completed","conclusion":"success","html_url":"https://github.com/acme/app/actions/runs/503","repository":{"full_name":"acme/app"}}]}""";
        var shadowedNeutral = RunCode(parseCode, shadowedNeutralWithSibling);
        Assert.Equal("red", shadowedNeutral["state"]!.GetValue<string>());
        Assert.True(shadowedNeutral["isRed"]!.GetValue<bool>());
        Assert.False(shadowedNeutral["isGreen"]!.GetValue<bool>());

        const string skippedBeforeSuccess = """{"total_count":2,"workflow_runs":[{"id":702,"workflow_id":2,"name":"Docs","head_sha":"44455559999","head_branch":"main","status":"completed","conclusion":"skipped","html_url":"https://github.com/acme/app/actions/runs/702","repository":{"full_name":"acme/app"}},{"id":701,"workflow_id":1,"name":"CI","head_sha":"44455559999","head_branch":"main","status":"completed","conclusion":"success","html_url":"https://github.com/acme/app/actions/runs/701","repository":{"full_name":"acme/app"}}]}""";
        var greenWithSkipped = RunCode(parseCode, skippedBeforeSuccess);
        Assert.True(greenWithSkipped["isGreen"]!.GetValue<bool>());
        Assert.Equal("CI", greenWithSkipped["workflowName"]!.GetValue<string>());
        Assert.Equal("main-ci-red-active:acme/app:main", greenWithSkipped["redTag"]!.GetValue<string>());
        Assert.Contains("(CI passed)", greenWithSkipped["summary"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.DoesNotContain("Docs passed", greenWithSkipped["summary"]!.GetValue<string>(), StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "integration")]
    public void The_main_health_watch_poll_does_not_filter_out_pending_runs_and_parser_fails_on_malformed_payloads()
    {
        var spec = Templates().Single(static t => t.Name == "main-health-watch-v1.yaml").Spec;
        var pollArgs = spec["nodes"]!.AsArray()
            .Select(static n => n!.AsObject())
            .Single(static n => string.Equals(n["id"]!.GetValue<string>(), "poll", StringComparison.Ordinal))["config"]!["arguments"]!.AsObject();
        Assert.False(pollArgs.ContainsKey("status"), "poll must not filter on status=completed or pending/in_progress sibling runs disappear from workflow_runs");

        var parseCode = MainHealthWatchParseCode();
        foreach (var bad in new[] { """{"message":"Not Found"}""", "\"gateway timeout\"", "null" })
        {
            var run = InProcessCodePort.Execute(parseCode, bad, TestContext.Current.CancellationToken);
            Assert.True(run.IsError, $"expected malformed payload {bad} to fail parse");
        }
    }

    [Fact, Trait("Lane", "integration")]
    public void Papercuts_skip_both_kinds_of_recent_decision_and_pass_only_the_first_unseen_finding()
    {
        var parse = PapercutConfig("parse");
        var report = """{"candidates":[{"signatureHash":"a","sampleSummary":"first"},{"signatureHash":"b","sampleSummary":"second"},{"signatureHash":"c","sampleSummary":"third"}]}""";
        JsonObject Pick(string facts)
        {
            var rendered = parse["input"]!.GetValue<string>()
                .Replace("{{mine.stdout}}", report, StringComparison.Ordinal)
                .Replace("{{seen.facts}}", facts, StringComparison.Ordinal);
            return RunCode(parse["code"]!.GetValue<string>(), JsonValue.Create(rendered).ToJsonString());
        }

        var result = Pick("""["papercut-to-lint Drafted a","papercut-to-lint Skipped b","papercut-to-lint Skipped cc"]""");
        Assert.Equal("c", result["topSignatureHash"]!.GetValue<string>());
        Assert.Equal("third", result["topSignature"]!.GetValue<string>());
        Assert.Equal("c", JsonNode.Parse(result["finding"]!.GetValue<string>())!["signatureHash"]!.GetValue<string>());
        Assert.False(Pick("""["papercut-to-lint Drafted a","papercut-to-lint Skipped b","papercut-to-lint Drafted c"]""")["found"]!.GetValue<bool>());
        Assert.Equal("a", Pick("[]")["topSignatureHash"]!.GetValue<string>());
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("human:cli", "open_draft", "true")]
    [InlineData("human:cli", "skip", "false")]
    [InlineData("human:mate", "open_draft", "false")]
    [InlineData("session:launch:abc", "open_draft", "false")]
    [InlineData("timeout", "open_draft", "false")]
    public async Task Papercuts_require_a_person_to_choose_open_draft(string actor, string answer, string expected)
    {
        var approve = PapercutConfig("approve");
        Assert.Equal("push", approve["action"]!.GetValue<string>());
        Assert.False(string.IsNullOrWhiteSpace(approve["question"]!.GetValue<string>()));
        var context = BlockFakes.Context(PapercutConfig("approved_by_human"), new(StringComparer.Ordinal)
        {
            ["approve.answer"] = answer,
            ["approve.answeredBy"] = actor,
        });
        var result = await new ConditionBlock().Execute(context, TestContext.Current.CancellationToken);
        Assert.True(result.IsSuccess);
        Assert.Equal([expected], result.Value.Taken);
    }

    [Fact, Trait("Lane", "unit")]
    public void Only_an_approved_answer_reaches_the_draft_and_all_other_decisions_start_a_cooldown()
    {
        var spec = PapercutTemplate();
        var edges = spec["edges"]!.AsArray();
        string[] Incoming(string destination) => [.. edges
            .Where(e => string.Equals(e!["to"]!.GetValue<string>(), destination, StringComparison.Ordinal))
            .Select(static e => $"{e!["from"]}.{e["output"]}")
            .Order(StringComparer.Ordinal)];

        Assert.Equal(["harvest.harvested"], Incoming("approve"));
        Assert.Equal(["approve.answered"], Incoming("approved_by_human"));
        Assert.Equal(["approved_by_human.true"], Incoming("draft"));
        Assert.Equal(["approve.timeout", "approved_by_human.false", "harvest.skipped"], Incoming("skipped"));
        Assert.Equal(["draft."], Incoming("drafted"));
        foreach (var id in new[] { "drafted", "skipped" })
        {
            var config = PapercutConfig(id);
            Assert.Equal("papercut-to-lint", config["memory"]!.GetValue<string>());
            Assert.Equal("30d", config["expires"]!.GetValue<string>());
            Assert.Equal("{{parse.result.topSignatureHash}}", config["tags"]!.AsArray().Single()!.GetValue<string>());
        }
    }

    private static JsonObject PapercutTemplate() =>
        Templates().Single(static t => t.Name == "papercut-to-lint-v1.yaml").Spec;

    private static JsonObject PapercutConfig(string id) =>
        PapercutTemplate()["nodes"]!.AsArray()
            .Single(n => string.Equals(n!["id"]!.GetValue<string>(), id, StringComparison.Ordinal))!["config"]!.AsObject();

    private static string MainHealthWatchParseCode() =>
        Templates().Single(static t => t.Name == "main-health-watch-v1.yaml").Spec["nodes"]!.AsArray()
            .Select(static n => n!.AsObject())
            .Single(static n => string.Equals(n["id"]!.GetValue<string>(), "parse", StringComparison.Ordinal))["config"]!["code"]!.GetValue<string>();

    private static JsonObject RunCode(string code, string jsonInput)
    {
        var run = InProcessCodePort.Execute(code, jsonInput, TestContext.Current.CancellationToken);
        Assert.True(run.IsSuccess, run.IsError ? run.Error.ToString() : string.Empty);
        return JsonNode.Parse(run.Value)!.AsObject();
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
