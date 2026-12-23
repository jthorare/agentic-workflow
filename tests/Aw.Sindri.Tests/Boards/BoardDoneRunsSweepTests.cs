using Aw.Kernel.Testing;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Testing.Workflow;
using Aw.Sindri.Tests.Views;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Boards;

/// <summary>A failed run of a card that reached Done since leaves Home and Needs you without a click (issue 5790).</summary>
[Lane(TestLane.Unit)]
public sealed class BoardDoneRunsSweepTests
{
    private static readonly BoardId _board = BoardId.From("brd_roadmap");

    private readonly ViewsHarness _h = new();
    private readonly InMemoryWorkflowRunStore _runs = new(new FakeTimeProvider(KnownInstants.Epoch));

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Only_the_failures_from_before_a_card_was_done_are_marked_seen()
    {
        await Insert(1, "crd_done", KnownInstants.Epoch);
        await Insert(2, "crd_archived", KnownInstants.Epoch);
        await Insert(3, "crd_working", KnownInstants.Epoch);
        await Insert(4, card: null, KnownInstants.Epoch);
        await Insert(5, "crd_gone", KnownInstants.Epoch);
        _h.Slice.Clock.Advance(TimeSpan.FromHours(1));
        await Board();
        await Add("crd_done", "Done");
        await Add("crd_working", "In Progress");
        await Add("crd_archived", "In Progress");
        await Move("crd_archived", "Shipped", archived: false);
        await Move("crd_archived", "Shipped", archived: true);
        _h.Slice.Clock.Advance(TimeSpan.FromHours(2));

        Assert.Equal(2, await Sweep());

        Assert.Equal(["nightly@3:3", "nightly@3:4", "nightly@3:5"], await Unseen(), StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_run_done_itself_started_stays_unseen_after_a_later_edit_and_after_the_archive()
    {
        await Board();
        await Add("crd_done", "In Progress");
        await Move("crd_done", "Done", archived: false);
        _h.Slice.Clock.Advance(TimeSpan.FromMinutes(1));
        await Insert(1, "crd_done", _h.Slice.Clock.GetUtcNow());
        _h.Slice.Clock.Advance(TimeSpan.FromHours(30));
        await _h.Fold(EventTypes.BoardCardDetailsSet, new BoardCardDetailsSet(BoardCardId.From("crd_done"), Notes: "later", Priority: null, Due: null, Labels: null));
        var edited = await Sweep();
        await Move("crd_done", "Done", archived: true);
        _h.Slice.Clock.Advance(TimeSpan.FromHours(2));

        Assert.Equal((0, 0), (edited, await Sweep()));

        Assert.Equal(["nightly@3:1"], await Unseen(), StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_card_moved_to_done_by_mistake_keeps_its_failures_for_an_hour()
    {
        await Insert(1, "crd_done", KnownInstants.Epoch);
        _h.Slice.Clock.Advance(TimeSpan.FromHours(1));
        await Board();
        await Add("crd_done", "Done");
        _h.Slice.Clock.Advance(TimeSpan.FromMinutes(59));
        var early = await Sweep();
        _h.Slice.Clock.Advance(TimeSpan.FromMinutes(1));

        Assert.Equal((0, 1), (early, await Sweep()));
    }

    private async Task<int> Sweep() => (await new BoardDoneRunsSweep(_h.Views, _runs, _h.Slice.Clock).Run(Token)).Value;

    private async Task<IEnumerable<string>> Unseen() => (await _runs.FailedUnseen(10, Token)).Value.Select(static r => r.Id.Value).Order(StringComparer.Ordinal);

    private Task Board() => _h.Fold(EventTypes.BoardCreated, new BoardCreated(_board, "Work", ["In Progress", "Shipped", "Done"], Repo: null));

    private Task Move(string card, string column, bool archived) =>
        _h.Fold(EventTypes.BoardCardMoved, new BoardCardMoved(BoardCardId.From(card), column, Version: 2) { Archived = archived });

    private Task Add(string card, string column) =>
        _h.Fold(EventTypes.BoardCardAdded, new BoardCardAdded(BoardCardId.From(card), _board, column, $"Title {card}", IssueKey: null, PrimaryPr: null));

    private async Task Insert(int occurrence, string? card, DateTimeOffset startedAt)
    {
        var trigger = card is null ? """{"kind":"manual"}""" : $$$"""{"kind":"manual","payload":{"cardId":"{{{card}}}"}}""";
        _ = (await _runs.Insert(
            new WorkflowRun(
                WorkflowRunId.Of(WorkflowSlug.From("nightly"), 3, occurrence), WorkflowId.From("WF-00000000000000000000000000000001"), 3, trigger, WorkflowRunStatus.Failed,
                Outputs: null, Error: "node 'agent' failed", ItemId: null, startedAt, startedAt.AddMinutes(2)),
            Token)).Value;
    }
}
