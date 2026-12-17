using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Interpolation;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Graph.Templates;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.NeedsYou;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Features.GetNeedsYou;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Workflow;
using Aw.Sindri.Tests.Views;
using Aw.Sindri.Tests.Workflow.Code;

namespace Aw.Sindri.Tests.Graph.Ops;

[Lane(TestLane.Unit)]
public sealed class BoardPipelineTests : IClassFixture<RoslynWarmup>
{
    private const string Project = "board-project-stage";
    private const string Plan = "board-plan-build";
    private const string Follow = "board-pr-follow-up";

    public BoardPipelineTests(RoslynWarmup warmup)
    {
        ArgumentNullException.ThrowIfNull(warmup);
    }

    private static JsonObject Card => new()
    {
        ["boardRepo"] = "org/app",
        ["cardId"] = "crd-1",
        ["version"] = 2,
        ["handsOff"] = false,
        ["issueKey"] = "ENG-1",
        ["primaryPr"] = "org/app#42",
        ["column"] = "Planned",
    };

    private static JsonObject Request => new()
    {
        ["cardId"] = "crd-1",
        ["version"] = 2,
        ["spec"] = "One \"source\" of truth",
        ["revision"] = "v1",
        ["pr"] = "org/app#42",
        ["head"] = new string('a', 40),
        ["prior"] = "approved scope",
        ["stage"] = "scope",
        ["event"] = "review",
        ["sender"] = "reviewer",
        ["author"] = "author",
        ["actorType"] = "User",
        ["body"] = "Reuse the classifier.",
    };

    [Theory]
    [InlineData("scope", "PRD")]
    [InlineData("tdd", "technical design")]
    [InlineData("design", "integration")]
    [InlineData("tickets", "issue drafts")]
    [InlineData("alpha", "integrated")]
    public void Selects_the_stage_and_ignores_a_caller_checkout(string stage, string expected)
    {
        var request = Request;
        request["stage"] = stage;
        request["repo"] = "elsewhere";
        var output = Read(Route(Project, Card, request));
        Assert.Equal("profile-app", output["repo"]!.GetValue<string>());
        Assert.Equal(stage, output["task"]!.GetValue<string>());
        var prompt = GraphTemplates.Find(Project)!.Spec.Nodes.Single(static node => node.Id.Value == "work").Config["prompt"]!.GetValue<string>();
        Assert.Contains(expected, prompt, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("boardRepo", "\"other/app\"")]
    [InlineData("version", "3")]
    [InlineData("handsOff", "true")]
    [InlineData("issueKey", "null")]
    [InlineData("issueKey", "\"\"")]
    [InlineData("cardId", "\"crd-2\"")]
    public void Rejects_wrong_changed_paused_or_unbound_cards(string key, string json)
    {
        var card = Card;
        card[key] = JsonNode.Parse(json);
        Assert.True(Route(Plan, card, Request).IsError);
    }

    [Theory]
    [InlineData("User", "reviewer", false, true)]
    [InlineData("User", "author", true, false)]
    [InlineData("Bot", "unknown", true, false)]
    [InlineData("Bot", "cursor[bot]", false, false)]
    [InlineData("Bot", "cursor[bot]", true, true)]
    public void Filters_comment_wakeups(string type, string sender, bool inline, bool expected)
    {
        var request = Request;
        request["actorType"] = type;
        request["sender"] = sender;
        request["inline"] = inline;
        Assert.Equal(expected, Read(Route(Follow, Card, request))["act"]!.GetValue<bool>());
    }

    [Fact]
    public void Rejects_a_different_pr_and_ignores_green_ci()
    {
        var request = Request;
        request["event"] = "ci";
        request["conclusion"] = "success";
        Assert.False(Read(Route(Follow, Card, request))["act"]!.GetValue<bool>());
        request["conclusion"] = "failure";
        Assert.True(Read(Route(Follow, Card, request))["act"]!.GetValue<bool>());
        request["pr"] = "org/app#43";
        Assert.True(Route(Follow, Card, request).IsError);
    }

    [Theory]
    [InlineData("other/app#42")]
    [InlineData("org/application#42")]
    public void Rejects_a_pr_bound_outside_the_board_repository(string pr)
    {
        var card = Card;
        card["primaryPr"] = pr;
        var request = Request;
        request["pr"] = pr;
        Assert.True(Route(Follow, card, request).IsError);
    }

    [Theory]
    [InlineData(39, 'a')]
    [InlineData(41, 'a')]
    [InlineData(40, 'A')]
    [InlineData(40, 'g')]
    public void Rejects_a_head_that_is_not_a_full_lowercase_sha(int length, char digit)
    {
        var request = Request;
        request["head"] = new string(digit, length);
        Assert.True(Route(Follow, Card, request).IsError);
    }

    [Theory]
    [InlineData(ClientLabel.Cli)]
    [InlineData(ClientLabel.Ui)]
    [InlineData(ClientLabel.None)]
    public void Takes_every_human_actor_and_no_session_actor(ClientLabel client)
    {
        Assert.True(Read(Execute(Plan, "human", _ => CallerContext.ActorOf(CallerClass.Human, client))).GetValue<bool>());
        Assert.True(Execute(Plan, "human", _ => CallerContext.ActorOf(CallerClass.Session, client)).IsError);
    }

    [Fact]
    public void Rejects_a_human_actor_with_no_client() =>
        Assert.True(Execute(Plan, "human", _ => CallerContext.ActorOf(CallerClass.Human, ClientLabel.Cli)[..^3]).IsError);

    [Fact]
    public void Stops_the_build_when_only_the_column_changed()
    {
        // A move raises the version too, and the test below covers the version. This one holds the version still.
        var moved = Card;
        moved["column"] = "Doing";
        Assert.True(Execute(Plan, "verify", key => key == "fresh.snapshot" ? moved : Card).IsError);
    }

    [Fact]
    public async Task Still_tells_the_owner_after_a_timed_out_run_has_ended()
    {
        var ct = TestContext.Current.CancellationToken;
        var spec = GraphTemplates.Find(Plan)!.Spec;
        var timeout = Assert.Single(spec.Edges, static edge => edge.Output == "timeout");
        Assert.Equal("decision", timeout.From.Value);
        Assert.DoesNotContain(spec.Edges, edge => edge.From == timeout.To);
        var last = spec.Nodes.Single(node => node.Id == timeout.To);
        var run = WorkflowRunId.From("app-plan@2:1");
        var views = new ViewsHarness();
        string? error = null;

        // The last step as the engine runs it: a notify step records its note and the run succeeds, a code step that throws fails the run.
        if (last.Type == "notify")
        {
            await views.Fold(EventTypes.WorkflowNotify, new WorkflowNotifyPayload(run, last.Id, last.Config["title"]!.GetValue<string>(), Body: null, "service:workflow"));
        }
        else
        {
            var ended = Execute(Plan, last.Id.Value, static _ => Card);
            Assert.True(ended.IsError);
            error = ended.Error.Message;
        }

        var status = error is null ? WorkflowRunStatus.Succeeded : WorkflowRunStatus.Failed;
        var runs = new InMemoryWorkflowRunStore(views.Slice.Clock);
        _ = (await runs.Insert(new WorkflowRun(run, WorkflowId.From("WF-00000000000000000000000000000001"), 2, """{"kind":"manual"}""", status, Outputs: null, error, ItemId: null, KnownInstants.Epoch, KnownInstants.Epoch.AddDays(1), WorkflowRunMode.Live, TestOptions: null, SeenAt: null), ct)).Value;
        await views.Fold(EventTypes.WorkflowRunFinished, new WorkflowRunFinishedPayload(run, error is null ? "succeeded" : "failed", error, "service:workflow", WorkflowRunMode.Live));

        var folded = (await views.Views.List<NeedsYouRowRecord>(ViewNames.NeedsYou, ct)).Value.Select(static record => record.Row);
        var row = Assert.Single([.. folded, .. await NeedsYouLiveRows.FailedRunRows(runs, new PassThroughScrubber(), ct)]);

        Assert.Contains("No answer for card crd-1 v2 in one day. Nothing was built. Start a new plan run.", row.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void Gives_the_revision_agent_the_task_its_action_key_selects()
    {
        var spec = GraphTemplates.Find(Plan)!.Spec;
        var prompt = spec.Nodes.Single(static node => node.Id.Value == "replan").Config["prompt"]!.GetValue<string>();
        Assert.Contains("plan — Plan only.", prompt, StringComparison.Ordinal);
        Assert.Contains("The owner rejected this proposal", prompt, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(Project)]
    [InlineData(Plan)]
    [InlineData(Follow)]
    public void Names_no_toolkit_file_the_sandboxed_agent_cannot_open(string name)
    {
        foreach (var node in GraphTemplates.Find(name)!.Spec.Nodes.Where(static node => node.Type == "run_agent"))
        {
            Assert.DoesNotContain("skills/", node.Config["prompt"]!.GetValue<string>(), StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Requires_a_human_and_the_same_card_after_the_wait()
    {
        Assert.True(Read(Route(Plan, Card, Request))["act"]!.GetValue<bool>());
        Assert.True(Read(Execute(Plan, "human", _ => "human:cli")).GetValue<bool>());
        Assert.True(Execute(Plan, "human", _ => "session:launch:abc").IsError);
        Assert.True(Execute(Plan, "human", _ => "timeout").IsError);
        Assert.True(Read(Execute(Plan, "verify", _ => Card)).GetValue<bool>());
        var newer = Card;
        newer["version"] = 3;
        Assert.True(Execute(Plan, "verify", key => key == "fresh.snapshot" ? newer : Card).IsError);
        var spec = GraphTemplates.Find(Plan)!.Spec;
        _ = Assert.Single(spec.Edges, static edge => edge.From.Value == "decision" && edge.Output == "answered");
        Assert.Equal("decision.answer != \"stop\"", spec.Nodes.Single(static node => node.Id.Value == "continue_plan").Config["when"]!.GetValue<string>());
        Assert.Equal("verify", Assert.Single(spec.Edges, static edge => edge.To.Value == "build").From.Value);
    }

    private static Result<string> Route(string name, JsonObject card, JsonObject request) =>
        Execute(name, "route", key => key == "card.snapshot" ? card : request);

    private static Result<string> Execute(string name, string id, Func<string, JsonNode?> lookup)
    {
        var config = GraphTemplates.Find(name)!.Spec.Nodes.Single(n => n.Id.Value == id).Config;
        var code = config["code"]!.GetValue<string>()
            .Replace("REPLACE_OWNER/REPLACE_REPO", "org/app", StringComparison.Ordinal)
            .Replace("REPLACE_PROFILE", "profile-app", StringComparison.Ordinal);
        var input = Template.Render(config["input"]!.GetValue<string>(), lookup);
        return InProcessCodePort.Execute(code, input?.ToJsonString() ?? "null", TestContext.Current.CancellationToken);
    }

    private static JsonNode Read(Result<string> result)
    {
        Assert.True(result.IsSuccess, result.IsError ? result.Error.Message : null);
        return JsonNode.Parse(result.Value)!;
    }
}
