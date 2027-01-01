using Aw.Sindri.Core;
using Aw.Sindri.Core.Connections.Polling;
using Aw.Sindri.Core.Events;

namespace Aw.Sindri.Tests.PollConnections;

public sealed class BoardPrObservationTests
{
    [Fact, Trait("Lane", "unit")]
    public async Task Synchronize_records_the_updated_head()
    {
        var world = await BoardPrWorld.Create(observe: true);
        var head = new string('a', 40);
        world.Poller.Events[EventKind.GitHubPrUpdated] = [BoardPrWorld.Pull("sync", EventKind.GitHubPrUpdated, "Acme/Web", 7, ("headSha", head))];
        _ = await world.Tick();
        Assert.Equal(new BoardPrObserved("acme/web", 7, "updated", "sync", "updated", head), Assert.Single(world.Observed()));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_linked_repository_with_no_workflow_trigger_records_its_changes_and_starts_nothing()
    {
        var world = await BoardPrWorld.Create(observe: true);
        world.Poller.Events[EventKind.GitHubPrMerged] = [BoardPrWorld.Pull("d1", EventKind.GitHubPrMerged, "Acme/Web", 7)];

        _ = await world.Tick();

        var observed = Assert.Single(world.Observed());
        Assert.Equal(new BoardPrObserved("acme/web", 7, "merged", "d1", "merged"), observed);
        Assert.Empty(world.Poll.Starter.Requests);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Checks_reviews_and_conflicts_record_their_outcome_and_review_requests_stay_silent()
    {
        var world = await BoardPrWorld.Create(observe: true);
        world.Poller.Events[EventKind.GitHubPrChecks] = [BoardPrWorld.Pull("c1", EventKind.GitHubPrChecks, "acme/web", 7, ("conclusion", "red"))];
        world.Poller.Events[EventKind.GitHubPrReviewSubmitted] = [BoardPrWorld.Pull("r1", EventKind.GitHubPrReviewSubmitted, "acme/web", 7, ("state", "changes_requested"))];
        world.Poller.Events[EventKind.GitHubPrConflict] = [BoardPrWorld.Pull("x1", EventKind.GitHubPrConflict, "acme/web", 7)];
        world.Poller.Events[EventKind.GitHubPrReviewRequested] = [BoardPrWorld.Pull("q1", EventKind.GitHubPrReviewRequested, "acme/web", 7)];

        _ = await world.Tick();

        Assert.Equal(["checks:red", "conflict:conflicting", "review:changes_requested"], world.Observed().Select(static o => $"{o.Kind}:{o.Outcome}").Order(StringComparer.Ordinal), StringComparer.Ordinal);
        Assert.DoesNotContain(EventKind.GitHubPrReviewRequested, world.Poller.Polled);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_change_in_a_repository_no_card_links_is_not_recorded()
    {
        var world = await BoardPrWorld.Create(observe: true);
        world.Poller.Events[EventKind.GitHubPrMerged] = [BoardPrWorld.Pull("d1", EventKind.GitHubPrMerged, "acme/other", 7)];

        _ = await world.Tick();

        Assert.Empty(world.Observed());
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Observation_is_off_until_the_profile_turns_it_on()
    {
        var world = await BoardPrWorld.Create(observe: false);
        world.Poller.Events[EventKind.GitHubPrMerged] = [BoardPrWorld.Pull("d1", EventKind.GitHubPrMerged, "acme/web", 7)];

        _ = await world.Tick();

        Assert.Empty(world.Observed());
        Assert.Empty(world.Poller.Polled);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_failed_append_keeps_the_cursor_and_a_repeated_delivery_records_once()
    {
        var world = await BoardPrWorld.Create(observe: true);
        world.Poller.Events[EventKind.GitHubPrMerged] = [BoardPrWorld.Pull("d1", EventKind.GitHubPrMerged, "acme/web", 7)];
        world.Ledger.FailAppend = static entry => string.Equals(entry.Envelope.Type, EventTypes.BoardPrObserved, StringComparison.Ordinal)
            ? SindriErrors.EngineUnavailable.With("the append is down")
            : null;

        _ = await world.Tick();
        Assert.Null((await world.Cursor(EventKind.GitHubPrMerged))?.Value);

        world.Ledger.FailAppend = null;
        world.Poll.Connections.Clock.Advance(TimeSpan.FromHours(1));
        _ = await world.Tick();
        world.Poll.Connections.Clock.Advance(TimeSpan.FromHours(1));
        world.Poller.Events[EventKind.GitHubPrMerged] = [.. world.Poller.Events[EventKind.GitHubPrMerged], BoardPrWorld.Pull("d2", EventKind.GitHubPrMerged, "acme/web", 8)];
        _ = await world.Tick();

        Assert.Equal(["d1", "d2"], world.Observed().Select(static o => o.Delivery), StringComparer.Ordinal);
        Assert.Equal("next", (await world.Cursor(EventKind.GitHubPrMerged))?.Value);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_failed_observation_still_starts_the_workflow_the_event_triggers()
    {
        var world = await BoardPrWorld.Create(observe: true);
        await world.Watch(EventKind.GitHubPrMerged);
        _ = await world.Tick();
        world.Poller.Events[EventKind.GitHubPrMerged] = [BoardPrWorld.Pull("d1", EventKind.GitHubPrMerged, "acme/web", 7)];
        world.Ledger.FailAppend = static entry => string.Equals(entry.Envelope.Type, EventTypes.BoardPrObserved, StringComparison.Ordinal)
            ? SindriErrors.EngineUnavailable.With("the append is down")
            : null;
        world.Poll.Connections.Clock.Advance(TimeSpan.FromHours(1));

        _ = await world.Tick();

        _ = Assert.Single(world.Poll.Starter.Requests);
        Assert.Empty(world.Observed());
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Unreadable_cards_still_poll_the_triggers_and_keep_the_observed_cursors()
    {
        var world = await BoardPrWorld.Create(observe: true);
        await world.Watch(EventKind.GitHubPrMerged);
        _ = await world.Tick();
        world.Cards.FailReads = true;
        world.Poller.Events[EventKind.GitHubPrMerged] = [BoardPrWorld.Pull("d1", EventKind.GitHubPrMerged, "acme/web", 7)];
        world.Poll.Connections.Clock.Advance(TimeSpan.FromHours(1));

        _ = await world.Tick();

        _ = Assert.Single(world.Poll.Starter.Requests);
        Assert.Equal("next", (await world.Cursor(EventKind.GitHubPrChecks))?.Value);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_disconnected_connection_keeps_its_observed_cursors()
    {
        var world = await BoardPrWorld.Create(observe: true);
        _ = await world.Tick();
        await world.Disconnect();
        world.Poll.Connections.Clock.Advance(TimeSpan.FromHours(1));

        _ = await world.Tick();

        Assert.Equal("next", (await world.Cursor(EventKind.GitHubPrChecks))?.Value);
    }
}
