using System.Globalization;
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
/// The 'skill-proposer' starter (issue 3787, piece 4, PR 1): its graph, the draft prompt's rules, and its three code bodies run on the inputs the engine renders
/// from their config. Each body is the exact text the template ships, compiled by the real compiler and run in process.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class SkillProposerTests : IClassFixture<RoslynWarmup>
{
    private static readonly JsonArray _skills = [Skill("review"), Skill("bugHunt"), Skill("syncDocs")];

    /// <summary>Takes the warm-up so xUnit builds it before the first fact; the fixture's work is done in its constructor.</summary>
    /// <param name="warmup">The warm-up, already run.</param>
    public SkillProposerTests(RoslynWarmup warmup)
    {
        ArgumentNullException.ThrowIfNull(warmup);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static GraphSpec Spec => GraphTemplates.Find("skill-proposer")!.Spec;

    private static readonly string[] _privateTypes = ["manual", "code", "skill_catalog", "for_each", "prompt", "condition", "run_agent", "collect", "notify"];

    private static JsonObject Pins() => new()
    {
        ["graphRevision"] = "3",
        ["sourceWindow"] = "2026-12-01/2026-12-08",
        ["classifier"] = "corrections-v1",
        ["targetSkillRevision"] = "0123abcd",
        ["fixtureManifestDigest"] = "sha256:aaaa",
        ["evaluationPolicy"] = "paired-matrix-v1",
    };

    private static JsonObject Report(string? missing = null, string? leak = null)
    {
        var report = new JsonObject
        {
            ["title"] = "Run the tests before saying done",
            ["rationale"] = leak ?? "Two independent fixes asked for proof first.",
            ["files"] = new JsonArray("skills/review/SKILL.md"),
            ["description"] = "Add a step that runs the tests.",
            ["checks"] = "selftest passed",
            ["failing_example"] = "An agent says done with a red suite.",
            ["counterexample"] = "A docs-only change with no suite says done.",
            ["owner"] = "review skill maintainers",
            ["retire_when"] = "a deterministic pre-commit check covers the same cases",
        };
        if (missing is not null)
        {
            _ = report.Remove(missing);
        }

        return report;
    }

    private static JsonObject EntryScope(JsonObject report) => new()
    {
        ["pick"] = new JsonObject { ["result"] = new JsonObject { ["skill"] = "review", ["why"] = "x" } },
        ["draft"] = new JsonObject { ["report"] = report, ["branch"] = "wf/skill-proposer/1-1-draft-1", ["commit"] = "0123abcd" },
    };

    [Fact]
    public void A_draft_with_its_failing_example_counterexample_owner_and_retirement_condition_is_ready()
    {
        var entry = Run("entry", EntryScope(Report()));

        Assert.Equal("ready", entry["status"]?.GetValue<string>());
        Assert.Empty(entry["missing"]?.AsArray() ?? [new JsonObject()]);
    }

    [Theory]
    [InlineData("failing_example")]
    [InlineData("counterexample")]
    [InlineData("owner")]
    [InlineData("retire_when")]
    public void A_draft_missing_one_of_the_four_is_held_and_names_it(string field)
    {
        var entry = Run("entry", EntryScope(Report(missing: field)));

        Assert.Equal("held", entry["status"]?.GetValue<string>());
        Assert.Equal([field], (entry["missing"]?.AsArray() ?? []).Select(static m => m!.GetValue<string>()), StringComparer.Ordinal);
    }

    [Theory]
    [InlineData("It came from /Users/someone/work.")]
    [InlineData("See transcript:00001111aaaa#4 for it.")]
    [InlineData("Ask person@example.com about it.")]
    [InlineData("The token ghp_0123456789abcdef0123 leaked.")]
    public void A_draft_whose_text_carries_a_path_a_session_ref_an_address_or_a_token_is_held_as_a_leak(string text)
    {
        var entry = Run("entry", EntryScope(Report(leak: text)));

        Assert.Equal("held", entry["status"]?.GetValue<string>());
        Assert.NotEmpty(entry["leaks"]?.AsArray() ?? []);
    }

    [Theory]
    [InlineData("owner", "person@example.com", "owner: address")]
    [InlineData("retire_when", "when /Users/someone/x is gone", "retire_when: path")]
    [InlineData("checks", "/Users/someone/repo/scripts/skill-evals.sh --selftest passed", "checks: path")]
    [InlineData("title", "Ask person@example.com", "title: address")]
    [InlineData("description", "token sk-0123456789abcdef here", "description: token")]
    public void Every_text_field_the_entry_returns_is_scanned_for_leaks(string field, string text, string leak)
    {
        var report = Report();
        report[field] = text;

        var entry = Run("entry", EntryScope(report));

        Assert.Equal("held", entry["status"]?.GetValue<string>());
        Assert.Contains(leak, (entry["leaks"]?.AsArray() ?? []).Select(static l => l!.GetValue<string>()), StringComparer.Ordinal);
    }

    [Fact]
    public void A_file_path_in_the_report_that_names_a_local_home_is_a_leak()
    {
        var report = Report();
        report["files"] = new JsonArray("skills/review/SKILL.md", "/home/someone/skills/review/SKILL.md");

        var entry = Run("entry", EntryScope(report));

        Assert.Equal("held", entry["status"]?.GetValue<string>());
        Assert.Contains("files: path", (entry["leaks"]?.AsArray() ?? []).Select(static l => l!.GetValue<string>()), StringComparer.Ordinal);
    }

    [Fact]
    public void Summary_counts_only_ready_drafts_and_a_held_line_names_why_without_the_leaked_title()
    {
        var held = Draft("bugHunt", "Ask person@example.com first");
        held["status"] = "held";
        held["missing"] = new JsonArray("owner");
        held["leaks"] = new JsonArray("title: address");
        var noStatus = Draft("syncDocs", "Update the changelog");
        _ = noStatus.Remove("status");
        JsonArray drafts = [Draft("review", "Run the tests before done"), held, noStatus];

        var summary = Run("summary", new JsonObject { ["gather"] = new JsonObject { ["items"] = drafts }, ["each"] = new JsonObject { ["count"] = 3 }, ["check"] = new JsonObject { ["result"] = new JsonObject { ["findings"] = 3 } } });

        Assert.Equal((1, 2), (summary["count"]!.GetValue<int>(), summary["held"]!.GetValue<int>()));
        var text = summary["text"]!.GetValue<string>();
        Assert.Contains("missing owner", text, StringComparison.Ordinal);
        Assert.Contains("leaks title: address", text, StringComparison.Ordinal);
        Assert.DoesNotContain("person@example.com", text, StringComparison.Ordinal);   // why: the summary is the notify body
        Assert.Contains("held, syncDocs", text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("skill-proposer")]
    [InlineData("review-learning-v1")]
    public void A_private_draft_cannot_publish_install_change_a_live_workflow_or_send_raw_evidence_to_a_provider(string template)
    {
        var spec = GraphTemplates.Find(template)?.Spec;

        Assert.NotNull(spec);
        Assert.All(spec.Nodes, n => Assert.Contains(n.Type, _privateTypes, StringComparer.Ordinal));
        var agent = spec.Nodes.Single(static n => n.Type == "run_agent");
        Assert.Equal(["outputs", "prompt", "repo", "timeout"], agent.Config.Select(static c => c.Key).Order(StringComparer.Ordinal), StringComparer.Ordinal);
        Assert.Contains("do not push and do not open a pull request", agent.Config["prompt"]!.GetValue<string>(), StringComparison.Ordinal);
        var asked = spec.Nodes.Where(static n => string.Equals(n.Type, "prompt", StringComparison.Ordinal) || string.Equals(n.Type, "run_agent", StringComparison.Ordinal)).Select(static n => n.Config["prompt"]!.GetValue<string>());
        Assert.All(asked, p => Assert.All(System.Text.RegularExpressions.Regex.Matches(p, @"\{\{item\.(?<field>\w+)", System.Text.RegularExpressions.RegexOptions.ExplicitCapture, TimeSpan.FromSeconds(1)),
            m => Assert.Contains(m.Groups["field"].Value, (string[])["mistake", "label"], StringComparer.Ordinal)));   // why: only the general phrase reaches a model, never refs, turns or evidence
    }

    [Fact]
    public void Each_review_learning_run_pins_its_graph_window_classifier_skill_revision_fixtures_and_policy()
    {
        var spec = GraphTemplates.Find("review-learning-v1")?.Spec;
        Assert.NotNull(spec);
        var pinned = Execute("pin", new JsonObject { ["trigger"] = new JsonObject { ["payload"] = Pins() } }, spec);
        var payload = Pins();
        _ = payload.Remove("fixtureManifestDigest");
        var unpinned = Execute("pin", new JsonObject { ["trigger"] = new JsonObject { ["payload"] = payload } }, spec);

        Assert.True(pinned.IsSuccess, pinned.IsError ? pinned.Error.Message : null);
        Assert.Equal("sha256:aaaa", JsonNode.Parse(pinned.Value)!["fixtureManifestDigest"]!.GetValue<string>());
        Assert.True(unpinned.IsError);
        Assert.Contains("fixtureManifestDigest", unpinned.Error.Message, StringComparison.Ordinal);
        Assert.Equal("pin", spec.Nodes[1].Id.Value);   // why: the pins are checked before any model or agent runs
    }

    [Fact]
    public void The_graph_lists_the_skills_then_matches_and_drafts_at_most_five_findings_and_it_validates_with_its_code_compiled()
    {
        var spec = Spec;

        Assert.Equal(["manual", "code", "skill_catalog", "for_each", "prompt", "code", "condition", "run_agent", "code", "collect", "code", "notify"], spec.Nodes.Select(static n => n.Type), StringComparer.Ordinal);
        var each = spec.Nodes.Single(static n => n.Type == "for_each");
        Assert.Equal(("{{check.result.top}}", 5), (each.Config["items"]!.GetValue<string>(), each.Config["maxItems"]!.GetValue<int>()));
        Assert.Contains(spec.Edges, static e => e.Output == "true" && e.To.Value == "draft");
        Assert.Equal("{{trigger.payload.repo}}", spec.Nodes.Single(static n => n.Type == "run_agent").Config["repo"]!.GetValue<string>());
        var result = Validator().Validate(spec, GraphMode.Activate);
        Assert.True(result.Passed, string.Join("; ", result.Findings));
        Assert.Empty(result.Findings);
    }

    [Fact]
    public void The_draft_prompt_names_only_the_free_eval_modes_and_forbids_a_real_eval_run_in_words()
    {
        var prompt = Spec.Nodes.Single(static n => n.Type == "run_agent").Config["prompt"]!.GetValue<string>();

        Assert.Contains("--selftest", prompt, StringComparison.Ordinal);
        Assert.Contains("--lint-descriptions", prompt, StringComparison.Ordinal);
        Assert.Contains("--dry-run", prompt, StringComparison.Ordinal);
        Assert.Contains("never run skill-evals.sh without --selftest, --lint-descriptions or --dry-run", prompt, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("skills/{{pick.result.skill}}/", prompt, StringComparison.Ordinal);
        Assert.DoesNotContain("{{item.refs}}", prompt, StringComparison.Ordinal);   // the agent sees the generic mistake, never the turns behind it
    }

    [Theory]
    [InlineData("""{"findings":[]}""")]
    [InlineData("""{"repo":"  ","findings":[]}""")]
    [InlineData("null")]
    public void A_payload_with_no_repo_fails_the_run_at_check_with_a_named_error(string payload)
    {
        var result = Execute("check", new JsonObject { ["trigger"] = new JsonObject { ["payload"] = JsonNode.Parse(payload) } });

        Assert.True(result.IsError);
        Assert.Contains("the payload needs 'repo'", result.Error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_payload_with_a_repo_and_no_findings_list_fails_naming_findings_and_a_full_one_passes()
    {
        var missing = Execute("check", new JsonObject { ["trigger"] = new JsonObject { ["payload"] = new JsonObject { ["repo"] = "toolkit" } } });
        var full = Execute("check", new JsonObject { ["trigger"] = new JsonObject { ["payload"] = new JsonObject { ["repo"] = "toolkit", ["findings"] = new JsonArray(1, 2) } } });

        Assert.Contains("the payload needs 'findings'", missing.Error.Message, StringComparison.Ordinal);
        Assert.Equal(2, JsonNode.Parse(full.Value)!["findings"]!.GetValue<int>());
    }

    [Fact]
    public void Check_hands_on_the_first_five_findings_in_order_and_still_counts_all_of_them()
    {
        var findings = new JsonArray();
        for (var i = 1; i <= 7; i++)
        {
            findings.Add((JsonNode)new JsonObject { ["label"] = "label" + i.ToString(CultureInfo.InvariantCulture), ["mistake"] = "mistake " + i.ToString(CultureInfo.InvariantCulture) });
        }

        var check = Run("check", new JsonObject { ["trigger"] = new JsonObject { ["payload"] = new JsonObject { ["repo"] = "toolkit", ["findings"] = findings } } });

        Assert.Equal(7, check["findings"]!.GetValue<int>());
        Assert.Equal(["label1", "label2", "label3", "label4", "label5"], check["top"]!.AsArray().Select(static f => f!["label"]!.GetValue<string>()), StringComparer.Ordinal);
    }

    [Fact]
    public void Summary_says_how_many_findings_were_past_the_top_five()
    {
        var summary = Run("summary", new JsonObject { ["gather"] = new JsonObject { ["items"] = new JsonArray() }, ["each"] = new JsonObject { ["count"] = 5 }, ["check"] = new JsonObject { ["result"] = new JsonObject { ["findings"] = 7 } } });

        var text = summary["text"]!.GetValue<string>();
        Assert.Contains("5 findings had no skill", text, StringComparison.Ordinal);
        Assert.Contains("2 more findings were past the top 5 and got no draft", text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("review", "review")]
    [InlineData("Review", "none")]
    [InlineData("rootCause", "none")]
    [InlineData("none", "none")]
    [InlineData("", "none")]
    public void Pick_keeps_a_skill_only_when_the_catalog_has_that_exact_name(string answered, string kept)
    {
        var picked = Run("pick", new JsonObject { ["skills"] = new JsonObject { ["skills"] = _skills.DeepClone() }, ["match"] = new JsonObject { ["answer"] = new JsonObject { ["skill"] = answered, ["why"] = "it runs the tests" } } });

        Assert.Equal(kept, picked["skill"]!.GetValue<string>());
    }

    [Fact]
    public void Pick_turns_an_answer_without_a_skill_field_into_none()
    {
        var picked = Run("pick", new JsonObject { ["skills"] = new JsonObject { ["skills"] = _skills.DeepClone() }, ["match"] = new JsonObject { ["answer"] = new JsonObject { ["why"] = 3 } } });

        Assert.Equal("none", picked["skill"]!.GetValue<string>());
    }

    [Fact]
    public void Entry_keeps_the_skill_the_report_and_the_branch_and_drops_what_is_malformed()
    {
        var entry = Run("entry", new JsonObject
        {
            ["pick"] = new JsonObject { ["result"] = new JsonObject { ["skill"] = "review", ["why"] = "x" } },
            ["draft"] = new JsonObject
            {
                ["report"] = new JsonObject { ["title"] = "Run the tests before done", ["files"] = new JsonArray("skills/review/SKILL.md", 7), ["checks"] = "selftest passed" },
                ["branch"] = "wf/skill-proposer/1-1-draft-1",
                ["commit"] = "0123abcd",
            },
        });

        Assert.Equal("review", entry["skill"]!.GetValue<string>());
        Assert.Equal("Run the tests before done", entry["title"]!.GetValue<string>());
        Assert.Equal(["skills/review/SKILL.md"], entry["files"]!.AsArray().Select(static f => f!.GetValue<string>()), StringComparer.Ordinal);
        Assert.Equal(("wf/skill-proposer/1-1-draft-1", "0123abcd", "selftest passed"), (entry["branch"]!.GetValue<string>(), entry["commit"]!.GetValue<string>(), entry["checks"]!.GetValue<string>()));
    }

    [Fact]
    public void Summary_counts_the_drafts_lists_each_and_says_how_many_findings_had_no_skill()
    {
        JsonArray drafts = [Draft("review", "Run the tests before done"), Draft("syncDocs", "Update the changelog")];

        var summary = Run("summary", new JsonObject { ["gather"] = new JsonObject { ["items"] = drafts }, ["each"] = new JsonObject { ["count"] = 3 }, ["check"] = new JsonObject { ["result"] = new JsonObject { ["findings"] = 3 } } });

        Assert.Equal(2, summary["count"]!.GetValue<int>());
        var text = summary["text"]!.GetValue<string>();
        Assert.Contains("review: Run the tests before done", text, StringComparison.Ordinal);
        Assert.Contains("1 finding had no skill", text, StringComparison.Ordinal);
    }

    private static JsonObject Skill(string name) => new() { ["name"] = name, ["description"] = $"what {name} does" };

    private static JsonObject Draft(string skill, string title) => new() { ["skill"] = skill, ["title"] = title, ["files"] = new JsonArray(), ["checks"] = "ok", ["branch"] = "wf/b", ["commit"] = "c", ["status"] = "ready" };

    private static GraphValidator Validator() => GraphFixtures.Validator(
        blocks: GraphBlockRegistry.Standard(new BlockFakes.RecordingNotifyPort(), new BlockFakes.ScriptedModelPort("{}"), more: [new CodeBlock(runner: null!), .. GraphBlockRegistry.SkillBlocks(new FakeSkillCatalog([]))]).Types,
        cron: (cron, zone) => CronExpression.TryParse(cron, zone, out _, out var problem) ? null : problem,
        condition: text => ConditionExpression.TryParse(text, out var expression, out var error) ? new ConditionParse(Error: null, expression!.References) : new ConditionParse(error, []),
        codeCheck: body => [.. new CodeCompiler().Compile(body, Token).Diagnostics.Select(static d => new CodeProblem(d.Line, d.Column, d.Id, d.Message))]);

    // why: the engine interpolates the node's 'input' with the run's values, then hands the code its JSON text; the same Template.Render runs here
    private static JsonNode Run(string nodeId, JsonObject scope)
    {
        var result = Execute(nodeId, scope);

        Assert.True(result.IsSuccess, result.IsError ? result.Error.Message : null);
        return JsonNode.Parse(result.Value)!;
    }

    private static Result<string> Execute(string nodeId, JsonObject scope, GraphSpec? spec = null)
    {
        var config = (spec ?? Spec).Nodes.Single(n => string.Equals(n.Id.Value, nodeId, StringComparison.Ordinal)).Config;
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
