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
    private static readonly DateTimeOffset _failedAt = KnownInstants.Epoch.AddMinutes(2);

    private readonly ViewsHarness _h = new();
    private readonly InMemoryWorkflowRunStore _runs = new(new FakeTimeProvider(KnownInstants.Epoch));

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Only_the_failures_a_done_card_left_behind_are_marked_seen()
    {
        await Insert(1, "crd_done", _failedAt);
        await Insert(2, "crd_archived", _failedAt);
        await Insert(3, "crd_working", _failedAt);
        await Insert(4, "crd_done", KnownInstants.Epoch.AddHours(2));   // it failed after the card was done: that is news
        await Insert(5, card: null, _failedAt);
        await Insert(6, "crd_gone", _failedAt);
        _h.Slice.Clock.Advance(TimeSpan.FromHours(1));
        await _h.Fold(EventTypes.BoardCreated, new BoardCreated(_board, "Work", ["In Progress", "Shipped", "Done"], Repo: null));
        await Add("crd_done", "Done");
        await Add("crd_working", "In Progress");
        await Add("crd_archived", "In Progress");
        await _h.Fold(EventTypes.BoardCardMoved, new BoardCardMoved(BoardCardId.From("crd_archived"), "Shipped", Version: 2) { Archived = true });

        var seen = await new BoardDoneRunsSweep(_h.Views, _runs, new FakeTimeProvider(KnownInstants.Epoch.AddHours(3))).Run(Token);

        Assert.Equal(2, seen.Value);
        var left = (await _runs.FailedUnseen(10, Token)).Value;
        Assert.Equal(["nightly@3:3", "nightly@3:4", "nightly@3:5", "nightly@3:6"], left.Select(static r => r.Id.Value).Order(StringComparer.Ordinal), StringComparer.Ordinal);
    }

    private Task Add(string card, string column) =>
        _h.Fold(EventTypes.BoardCardAdded, new BoardCardAdded(BoardCardId.From(card), _board, column, $"Title {card}", IssueKey: null, PrimaryPr: null));

    private async Task Insert(int occurrence, string? card, DateTimeOffset endedAt)
    {
        var trigger = card is null ? """{"kind":"manual"}""" : $$$"""{"kind":"manual","payload":{"cardId":"{{{card}}}"}}""";
        _ = (await _runs.Insert(
            new WorkflowRun(
                WorkflowRunId.Of(WorkflowSlug.From("nightly"), 3, occurrence), WorkflowId.From("WF-00000000000000000000000000000001"), 3, trigger, WorkflowRunStatus.Failed,
                Outputs: null, Error: "node 'agent' failed", ItemId: null, KnownInstants.Epoch, endedAt),
            Token)).Value;
    }
}
