using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Docs;
using Aw.Sindri.Core.Graph.Expressions;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Schedule;
using Aw.Sindri.Core.Graph.Validation;
using Aw.Sindri.Core.Triage;
using Aw.Sindri.Infrastructure.WorkflowDocs;
using Aw.Sindri.Testing.Boards;
using Aw.Sindri.Testing.Forge;
using Aw.Sindri.Testing.Skills;
using Aw.Sindri.Testing.Workflow;
using Aw.Sindri.Tests.Graph.Blocks;
using Aw.Sindri.Tests.Toolkits;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Graph.Docs;

[Lane(TestLane.Unit)]
public sealed class WorkflowDocsTests
{
    private static readonly string[] _concepts = ["spec", "references", "conditions", "concurrency", "runs"];

    private static GraphBlockRegistry Registry() => GraphBlockRegistry.Standard(
        new BlockFakes.RecordingNotifyPort(),
        new BlockFakes.ScriptedModelPort("{}"),
        more: [.. GraphBlockRegistry.FlowBlocks(new FlowFakes.MemorySeenStore(), new FlowFakes.RecordingItemPort(), new FlowFakes.ScriptedCallPort(), new FlowFakes.ScriptedHttpPort()),
            .. GraphBlockRegistry.ParkingBlocks(new BlockFakes.RecordingQuestionPort(), new FakeTimeProvider()),
            .. GraphBlockRegistry.ResultBlocks(new FlowFakes.ScriptedResultPort()),
            .. GraphBlockRegistry.PrWaitBlocks(new FakePullRequests(["github.com"])),
            .. GraphBlockRegistry.PrReviewBlocks(null!, new FakePullRequests(["github.com"]), null!),
            .. GraphBlockRegistry.MemoryBlocks(new BlockFakes.RecordingMemoryPort()),
            new BoardCardBlock(views: null!, ledger: null!, progress: null!),
            new BoardListCardsBlock(views: null!, ledger: null!, progress: null!),
            .. GraphBlockRegistry.BoardWriteBlocks(new FakeBoardWritePort()),
            new CallToolBlock(new FakeRunningToolkits([]), new NoConnections()),
            .. GraphBlockRegistry.CodeBlocks(new FlowFakes.ScriptedCodePort()),
            .. GraphBlockRegistry.TranscriptBlocks(new FakeGraphTranscripts([]), new FakeTimeProvider()),
            .. GraphBlockRegistry.BoardSettleBlocks(new FakeBoardSettlePort()),
            .. GraphBlockRegistry.ProofBlocks(null!, null!),
            .. GraphBlockRegistry.BoardWakeBlocks(new FakeBoardWakePort()),
            .. GraphBlockRegistry.DraftPullBlocks(new NoDraftPulls()),
            .. GraphBlockRegistry.TriageBlocks(new NoTriagePort()),
            .. GraphBlockRegistry.SkillBlocks(new FakeSkillCatalog([])),
            .. GraphBlockRegistry.LinearStateBlocks(new FakeLinearStatePort()),
            .. GraphBlockRegistry.RunSkillBlocks(new SkillBlocksStub(SkillFixtures.Review)),   // as the host composes it, with the page example's 'review' block loaded
            .. GraphBlockRegistry.MetaGateBlocks(FakeMetaGatePort.NoTeam("no team in the docs test")),
            .. GraphBlockRegistry.GateBlocks(new FakeCommandGatePort(), new PairedPhone(live: true), new FakeTimeProvider())]);

    // why: the docs only need 'call_tool' registered; no example reaches a connection, so every call is refused
    private sealed class NoConnections : IConnectionToolPort
    {
        public ValueTask<Result<IReadOnlyList<ConnectionTool>>> ListTools(string connection, CancellationToken cancellationToken) =>
            ValueTask.FromResult(Results.Failure<IReadOnlyList<ConnectionTool>>(SindriErrors.ConnectionNotFound.With($"no connection '{connection}'")));

        public ValueTask<Result<string>> Call(string connection, string tool, string argumentsJson, CancellationToken cancellationToken) =>
            ValueTask.FromResult(Results.Failure<string>(SindriErrors.ConnectionNotFound.With($"no connection '{connection}'")));
    }

    // why: the docs only need 'open_draft_pr' registered; no example pushes anything
    private sealed class NoDraftPulls : IDraftPullPort
    {
        public ValueTask<Result<DraftPullMade>> Publish(DraftPullAsk ask, CancellationToken cancellationToken) =>
            ValueTask.FromResult(Results.Failure<DraftPullMade>(SindriErrors.GraphBlockFailed.With("the docs test publishes nothing")));
    }

    private static GraphValidator Validator() => new(new GraphValidationContext(
        Registry().Types,
        new GraphFixtures.RepoWorld(GraphLookup.Known),
        (cron, zone) => CronExpression.TryParse(cron, zone, out _, out var problem) ? null : problem,
        text => ConditionExpression.TryParse(text, out var expression, out var error) ? new ConditionParse(Error: null, expression!.References) : new ConditionParse(error, [])));

    private static string Top(string question) => WorkflowDocSearch.Search(EmbeddedWorkflowDocs.Load(), question)[0].Page.Slug;

    [Fact]
    public void Every_block_page_has_an_example_spec_that_validates()
    {
        var pages = EmbeddedWorkflowDocs.Load().Where(static p => p.BlockType is not null).ToList();
        Assert.NotEmpty(pages);
        foreach (var page in pages)
        {
            var examples = page.JsonExamples();
            Assert.True(examples.Count > 0, $"page '{page.Slug}' has no json example");
            foreach (var json in examples)
            {
                var spec = GraphJson.Parse(json);
                Assert.True(spec.IsSuccess, $"page '{page.Slug}': {(spec.IsError ? spec.Error.Message : string.Empty)}");
                Assert.Contains(spec.Value.Nodes, n => string.Equals(n.Type, page.BlockType, StringComparison.Ordinal));
                var result = Validator().Validate(spec.Value, GraphMode.Activate);
                Assert.True(result.Passed, $"page '{page.Slug}': {string.Join("; ", result.Findings)}");
            }
        }
    }

    [Fact]
    public void Every_json_example_on_a_concept_page_validates()
    {
        var pages = EmbeddedWorkflowDocs.Load().Where(static p => p.BlockType is null).ToList();
        Assert.Contains(pages, static p => p.JsonExamples().Count > 0);
        foreach (var json in pages.SelectMany(static p => p.JsonExamples()))
        {
            var spec = GraphJson.Parse(json);
            Assert.True(spec.IsSuccess, spec.IsError ? spec.Error.Message : string.Empty);
            var result = Validator().Validate(spec.Value, GraphMode.Activate);
            Assert.True(result.Passed, string.Join("; ", result.Findings));
        }
    }

    [Fact]
    public void Every_registered_block_has_a_page()
    {
        var pages = EmbeddedWorkflowDocs.Load();

        foreach (var type in Registry().Types.Keys)
        {
            Assert.Contains(pages, p => string.Equals(p.BlockType, type, StringComparison.Ordinal));
        }

        foreach (var block in pages.Select(static p => p.BlockType).OfType<string>())
        {
            Assert.True(Registry().Types.ContainsKey(block), $"page 'block-{block}' describes a block this build does not have");
        }
    }

    [Fact]
    public void The_concept_pages_are_there_and_each_has_a_title()
    {
        var pages = EmbeddedWorkflowDocs.Load();

        foreach (var id in _concepts)
        {
            var page = Assert.Single(pages, p => string.Equals(p.Slug, id, StringComparison.Ordinal));
            Assert.False(string.IsNullOrWhiteSpace(page.Title));
        }
    }

    // why: a timer question must land on the schedule trigger, not the polling trigger ('connection_event') next to it
    [Fact]
    public void A_question_about_running_on_a_timer_finds_the_schedule_block_page()
        => Assert.Equal("block-schedule", Top("how do I run a workflow every weekday morning on a cron timer"));

    [Fact]
    public void A_question_about_telling_the_owner_finds_the_notify_block_page()
        => Assert.Equal("block-notify", Top("send the owner a notification in the Needs-you list"));

    [Fact]
    public void A_question_about_asking_the_model_finds_the_prompt_block_page()
        => Assert.Equal("block-prompt", Top("ask the model a question and get JSON back"));

    [Fact]
    public void A_question_about_overlapping_runs_finds_the_concurrency_page()
        => Assert.Equal("concurrency", Top("what happens when a second run starts while one is in flight, queue or unlimited"));

    [Fact]
    public void A_question_about_auto_filling_a_board_finds_the_board_auto_fill_page()
        => Assert.Equal("board-auto-fill", Top("auto-fill board backlog concurrency hands-off"));

    [Fact]
    public void A_question_with_no_matching_word_finds_nothing_and_the_hit_count_is_capped()
    {
        var pages = EmbeddedWorkflowDocs.Load();

        Assert.Empty(WorkflowDocSearch.Search(pages, "zzzzqqqq xylophone"));
        Assert.Empty(WorkflowDocSearch.Search(pages, "   "));
        Assert.Equal(2, WorkflowDocSearch.Search(pages, "workflow node block", max: 2).Count);
    }

    [Fact]
    public void A_word_no_page_contains_does_not_hide_the_pages_the_other_words_find()
    {
        var pages = new[]
        {
            new WorkflowDocPage("block-notify", "Notify", "# Notify\n\nSends you a message."),
            new WorkflowDocPage("spec", "The spec", "# The spec\n\nNodes and edges."),
        };

        var hits = WorkflowDocSearch.Search(pages, "notify slack");

        Assert.Equal(["block-notify"], hits.Select(static h => h.Page.Slug), StringComparer.Ordinal);
        Assert.False(double.IsNaN(hits[0].Score));
    }

    [Fact]
    public void Search_orders_by_score_then_page_slug_and_a_heading_beats_a_passing_mention()
    {
        var pages = new[]
        {
            new WorkflowDocPage("b-page", "Other", "# Other\n\nA note that mentions retries once."),
            new WorkflowDocPage("a-page", "Retries", "# Retries\n\nHow retries work."),
            new WorkflowDocPage("c-page", "Third", "# Third\n\nNothing here."),
        };

        var hits = WorkflowDocSearch.Search(pages, "retries");

        Assert.Equal(["a-page", "b-page"], hits.Select(static h => h.Page.Slug), StringComparer.Ordinal);
        Assert.True(hits[0].Score > hits[1].Score);
    }

    [Fact]
    public void JsonExamples_returns_each_json_fence_and_ignores_other_fences()
    {
        var page = new WorkflowDocPage("block-x", "X", "# X\n\n```json\n{\"a\":1}\n```\n\n```text\nnot json\n```\n\n```json\n{\"b\":2}\n```\n");

        Assert.Equal(["{\"a\":1}", "{\"b\":2}"], page.JsonExamples());
        Assert.Equal("x", page.BlockType);
        Assert.Null(new WorkflowDocPage("spec", "Spec", "# Spec").BlockType);
    }

    /// <summary>A triage port that holds every question: the docs test only validates the page's example, it never runs it.</summary>
    private sealed class NoTriagePort : ITriageAnswerPort
    {
        public ValueTask<Result<TriageAnswered>> Answer(WorkflowRunId run, TriageAnswerAsk answer, CancellationToken cancellationToken) =>
            ValueTask.FromResult<Result<TriageAnswered>>(new TriageAnswered(TriageOutcome.Held, TriageRisk.High, Answer: null));
    }
}
