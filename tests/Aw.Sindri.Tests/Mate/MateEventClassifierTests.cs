using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Mate;

namespace Aw.Sindri.Tests.Mate;

public sealed class MateEventClassifierTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static BoardCardId Card => MateScanWorld.Card('1');

    [Fact, Trait("Lane", "integration")]
    public async Task A_run_wakes_with_the_card_its_binding_named_before_the_cursor_and_an_unrelated_run_stays_silent()
    {
        using var world = new MateScanWorld();
        _ = await world.Start(MateScanWorld.Run(1), Card);
        _ = await world.Start(MateScanWorld.Run(2), Card);
        var cursor = await world.Start(MateScanWorld.Run(3), Card);
        _ = await world.Finish(MateScanWorld.Run(1), "succeeded");
        _ = await world.Finish(MateScanWorld.Run(2), "failed");
        _ = await world.Add(EventTypes.WorkflowRunCancelled, new WorkflowRunCancelledPayload(MateScanWorld.Run(3), Reason: null, "owner", "live"));
        _ = await world.Finish(MateScanWorld.Run(9), "failed");

        var found = await world.Scan(cursor);

        Assert.Equal([MateEventKind.RunSucceeded, MateEventKind.RunFailed, MateEventKind.RunCancelled], found.Select(static e => e.Kind));
        Assert.All(found, static e => Assert.Equal(Card, e.Card));
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_waiting_agent_wakes_only_when_its_run_works_for_a_card()
    {
        using var world = new MateScanWorld();
        _ = await world.Start(MateScanWorld.Run(1), Card);
        var linked = LaunchId.From("LCH-" + new string('1', 32));
        var other = LaunchId.From("LCH-" + new string('2', 32));
        _ = await world.Add(EventTypes.LaunchStarted, MateLaunches.Started(linked, MateScanWorld.Run(1)));
        _ = await world.Add(EventTypes.LaunchStarted, MateLaunches.Started(other, MateScanWorld.Run(9)));
        _ = await world.Add(EventTypes.LaunchOwnerWaiting, new LaunchOwnerWaiting(linked, MatePending.Item(1), "question", ResultPath: "r"));
        _ = await world.Add(EventTypes.LaunchOwnerWaiting, new LaunchOwnerWaiting(other, MatePending.Item(1), "question", ResultPath: "r"));

        var found = Assert.Single(await world.Scan());

        Assert.Equal((MateEventKind.OwnerWaiting, linked.Value, "question"), (found.Kind, found.Subject, found.Code));
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_blocked_move_reports_its_reason_and_a_successful_one_wakes_once()
    {
        using var world = new MateScanWorld();
        _ = await world.Add(EventTypes.BoardBindingSettled, new BoardBindingSettled(Card, Moved: false, BoardAutoMoveReasons.HandsOff));
        _ = await world.Add(EventTypes.BoardCardMoved, new BoardCardMoved(Card, "Done", 3));
        _ = await world.Add(EventTypes.BoardBindingSettled, new BoardBindingSettled(Card, Moved: true, BoardAutoMoveReasons.Moved, "Done"));

        var found = await world.Scan();

        Assert.Equal([(MateEventKind.MoveBlocked, BoardAutoMoveReasons.HandsOff), (MateEventKind.CardMoved, null)], found.Select(static e => (e.Kind, e.Code)));
    }

    // why: a red base branch holds every red card at once, and the card's own line says it
    [Theory, Trait("Lane", "integration")]
    [InlineData(BoardAutoMoveReasons.MainRed)]
    [InlineData(BoardAutoMoveReasons.MainRedOver)]
    [InlineData(BoardAutoMoveReasons.MainRedGaveUp)]
    [InlineData("main-red-cleared")]
    public async Task A_card_that_waits_for_its_base_branch_is_no_news_for_the_Mate(string reason)
    {
        using var world = new MateScanWorld();
        _ = await world.Add(EventTypes.BoardBindingSettled, new BoardBindingSettled(Card, Moved: false, reason));

        Assert.Empty(await world.Scan());
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Pending_requests_and_questions_wake_once_with_no_card_and_resolved_ones_never()
    {
        using var world = new MateScanWorld();
        var waiting = MatePending.Filed(1);
        _ = await world.Add(EventTypes.RequestFiled, waiting);
        var decided = MatePending.Filed(2);
        _ = await world.Add(EventTypes.RequestFiled, decided);
        var closed = MatePending.Filed(3, MatePending.Item(3));
        _ = await world.Add(EventTypes.RequestFiled, closed);
        _ = await world.Add(EventTypes.WorkflowQuestion, MatePending.Question(MateScanWorld.Run(1), "ask"));
        _ = await world.Add(EventTypes.WorkflowQuestion, MatePending.Question(MateScanWorld.Run(2), "answered"));
        _ = await world.Add(EventTypes.WorkflowQuestion, MatePending.Question(MateScanWorld.Run(3), "cancelled"));
        _ = await world.Add(EventTypes.DecisionRecorded, MatePending.Decided(decided.Decision));
        _ = await world.Add(EventTypes.ItemStateChanged, MatePending.Closed(MatePending.Item(3)));
        _ = await world.Add(EventTypes.WorkflowAnswered, new WorkflowAnsweredPayload(MateScanWorld.Run(2), NodeId.From("answered"), "yes", "owner"));
        _ = await world.Add(EventTypes.WorkflowRunCancelled, new WorkflowRunCancelledPayload(MateScanWorld.Run(3), Reason: null, "owner", "live"));

        var found = await world.Scan();

        Assert.Equal([(MateEventKind.DecisionOpened, waiting.Decision.Value), (MateEventKind.AskOpened, MateScanWorld.Run(1).Value)], found.Select(static e => (e.Kind, e.Subject)));
        Assert.All(found, static e => Assert.Null(e.Card));
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_pull_request_change_wakes_only_while_a_card_linked_it_even_after_the_card_is_gone()
    {
        using var world = new MateScanWorld();
        _ = await world.Add(EventTypes.BoardPrObserved, new BoardPrObserved("acme/web", 7, "merged", "d0", "merged"));
        _ = await world.Add(EventTypes.BoardCardLinked, new BoardCardLinked(Card, BoardCardLinkKind.Pr, "Acme/Web#7", From: null));
        _ = await world.Add(EventTypes.BoardPrObserved, new BoardPrObserved("acme/web", 7, "updated", "sync", "updated", new string('a', 40)));
        _ = await world.Add(EventTypes.BoardPrObserved, new BoardPrObserved("acme/web", 7, "checks", "d1", "red"));
        _ = await world.Add(EventTypes.BoardCardRemoved, new BoardCardRemoved(Card));
        _ = await world.Add(EventTypes.BoardPrObserved, new BoardPrObserved("acme/web", 7, "conflict", "d2", "conflicting"));

        var found = Assert.Single(await world.Scan());

        Assert.Equal((MateEventKind.PrChecks, "acme/web#7", "red"), (found.Kind, found.Subject, found.Code));
        Assert.Equal(Card, found.Card);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_replaced_primary_pull_request_stays_linked_to_its_card()
    {
        using var world = new MateScanWorld();
        _ = await world.Add(EventTypes.BoardCardPrBound, new BoardCardPrBound(Card, "acme/web#7", 2));
        var cursor = await world.Add(EventTypes.BoardCardPrBound, new BoardCardPrBound(Card, "acme/web#8", 3));
        _ = await world.Add(EventTypes.BoardPrObserved, new BoardPrObserved("acme/web", 7, "merged", "d1", "merged"));
        _ = await world.Add(EventTypes.BoardPrObserved, new BoardPrObserved("acme/web", 8, "review", "d2", "approved"));

        Assert.Equal(["acme/web#7", "acme/web#8"], (await world.Scan(cursor)).Select(static e => e.Subject), StringComparer.Ordinal);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_run_linked_after_its_agent_started_still_wakes_when_the_agent_waits()
    {
        using var world = new MateScanWorld();
        var launch = LaunchId.From("LCH-" + new string('1', 32));
        _ = await world.Add(EventTypes.LaunchStarted, MateLaunches.Started(launch, MateScanWorld.Run(1)));
        _ = await world.Add(EventTypes.BoardCardLinked, new BoardCardLinked(Card, BoardCardLinkKind.Run, MateScanWorld.Run(1).Value, From: null));
        _ = await world.Add(EventTypes.LaunchOwnerWaiting, new LaunchOwnerWaiting(launch, MatePending.Item(1), "question", ResultPath: "r"));

        Assert.Equal(launch.Value, Assert.Single(await world.Scan()).Subject);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_pull_request_record_of_an_unknown_kind_offers_nothing()
    {
        using var world = new MateScanWorld();
        _ = await world.Add(EventTypes.BoardPrObserved, new BoardPrObserved("acme/web", 7, "renamed", "d1", "other"));

        var found = await world.Classifier().Classify(0, 1, Cancel);

        Assert.True(found.IsError);
        Assert.Equal("SND-MATE-004", found.Error.Code);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task The_same_cursor_and_cutoff_yield_the_same_events_across_page_boundaries_and_nothing_past_the_cutoff()
    {
        using var world = new MateScanWorld();
        for (var i = 1; i <= 100; i++)
        {
            _ = await world.Start(MateScanWorld.Run(i), Card);
            _ = await world.Finish(MateScanWorld.Run(i), "failed");
        }

        var whole = await world.Scan(0, 200);
        var first = await world.Scan(0, 129);
        var rest = await world.Scan(129, 200);

        Assert.Equal(100, whole.Count);
        Assert.Equal(whole, [.. first, .. rest]);
        Assert.Equal(whole.Take(30), await world.Scan(0, 60));
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Ended_runs_leave_no_lookup_and_the_scratch_file_goes_with_the_scan()
    {
        using var world = new MateScanWorld();
        _ = await world.Add(EventTypes.BoardCardLinked, new BoardCardLinked(Card, BoardCardLinkKind.Pr, "acme/web#7", From: null));
        for (var i = 1; i <= 500; i++)
        {
            _ = await world.Start(MateScanWorld.Run(i), Card);
            _ = await world.Finish(MateScanWorld.Run(i), "succeeded");
        }

        var found = (await world.Classifier().Classify(0, 1001, Cancel)).Value;

        Assert.Equal(0, found.Count(MateScanSlot.Run));
        Assert.Equal(1, found.Count(MateScanSlot.Link));
        found.Dispose();
        Assert.Empty(Directory.EnumerateFiles(world.Directory));
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_full_scratch_store_offers_nothing_and_leaves_no_file()
    {
        using var world = new MateScanWorld();
        for (var i = 1; i <= 2000; i++)
        {
            _ = await world.Start(MateScanWorld.Run(i), Card);
        }

        var found = await world.Classifier(maxBytes: 64 * 1024).Classify(0, 2000, Cancel);

        Assert.True(found.IsError);
        Assert.Equal("SND-MATE-004", found.Error.Code);
        Assert.Empty(Directory.EnumerateFiles(world.Directory));
    }
}
