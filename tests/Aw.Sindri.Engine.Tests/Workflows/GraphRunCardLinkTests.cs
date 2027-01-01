using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Infrastructure.Workflows.Activities;
using Aw.Sindri.Testing.Workflow;
using Microsoft.Extensions.Time.Testing;
using Temporalio.Testing;

namespace Aw.Sindri.Tests.Workflows;

/// <summary>A run that names a board card is linked on it when it starts, whoever started it (issue 6294).</summary>
[Lane(TestLane.Unit)]
public sealed class GraphRunCardLinkTests
{
    private const string Named = """{"kind":"manual","payload":{"cardId":"crd_one"}}""";

    private readonly Port _cards = new();
    private readonly InMemoryWorkflowRunStore _runs = new(new FakeTimeProvider(KnownInstants.Epoch));
    private readonly SliceHarness _harness = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_run_that_names_a_card_is_linked_on_it()
    {
        var run = await Begin(Named, WorkflowRunMode.Live);

        var link = Assert.Single(_cards.Links);
        Assert.Equal((BoardCardId.From("crd_one"), BoardCardLinkKind.Run, run.Value), (link.Card, link.Kind, link.Reference));
    }

    [Theory]
    [InlineData("""{"kind":"manual"}""", WorkflowRunMode.Live)]
    [InlineData(Named, WorkflowRunMode.Test)]
    public async Task A_run_with_no_card_and_a_test_run_link_nothing(string trigger, string mode)
    {
        _ = await Begin(trigger, mode);

        Assert.Empty(_cards.Links);
    }

    [Fact]
    public async Task A_card_that_refuses_the_link_does_not_stop_the_run()
    {
        _cards.Refusal = SindriErrors.CardHandsOff.With("The card crd_one is hands-off");

        var run = await Begin(Named, WorkflowRunMode.Live);

        Assert.Equal(WorkflowRunStatus.Running, (await _runs.Get(run, Token)).Value.Status);
        Assert.Contains(_harness.Store.Events, static e => e.Envelope.Type == EventTypes.WorkflowRunStarted);
    }

    /// <summary>A board that takes every link, or refuses it with <see cref="Refusal"/>.</summary>
    private sealed class Port : IBoardWritePort
    {
        public List<BoardCardToLink> Links { get; } = [];

        public Error? Refusal { get; set; }

        public ValueTask<Result<BoardMade>> CreateBoard(BoardToCreate board, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<BoardCardMade>> UpsertCard(BoardCardToUpsert card, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<BoardCardMovedResult>> MoveCard(BoardCardToMove move, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<BoardCardLinkedResult>> LinkCard(BoardCardToLink link, CancellationToken cancellationToken)
        {
            if (Refusal is { } refused)
            {
                return ValueTask.FromResult(Results.Failure<BoardCardLinkedResult>(refused));
            }

            Links.Add(link);
            return ValueTask.FromResult(Results.Success(new BoardCardLinkedResult(link.Card, Version: 1, PrimaryPr: null, Changed: true)));
        }
    }

    private async Task<WorkflowRunId> Begin(string trigger, string mode)
    {
        _ = await _harness.HoldLease();
        var run = WorkflowRunId.From("nightly@1:1");
        var row = new WorkflowRun(run, WorkflowId.From("WF-" + new string('1', 32)), 1, trigger, WorkflowRunStatus.Queued, Outputs: null, Error: null, ItemId: null, KnownInstants.Epoch, EndedAt: null) { Mode = mode };
        Assert.True((await _runs.Insert(row, Token)).IsSuccess);
        var activities = new GraphRunActivities(_runs, workflows: null!, queue: null!, new GraphMirror(_harness.Store, _harness.Held, _harness.Events), new GraphRunAftermath(items: null!, boards: null!, _cards));
        await new ActivityEnvironment().RunAsync(() => activities.BeginAsync(run));
        return run;
    }
}
