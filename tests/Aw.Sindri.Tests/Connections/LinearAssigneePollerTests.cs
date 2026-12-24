using System.Globalization;
using System.Net;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Connections.Polling;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Connections;

/// <summary>
/// Linear assignee polling (#5249): native 'linear.issue.assigned' event with immutable IDs, baseline skipping,
/// history pagination beyond 25 entries, and rate-limit recovery without missing or duplicating events.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class LinearAssigneePollerTests
{
    private const string Before = "2026-12-18T09:00:00Z";

    [Fact]
    public async Task An_assignment_history_entry_maps_to_linear_issue_assigned_with_immutable_ids()
    {
        var provider = new FakeProvider();
        provider.AddLinearIssue(ProviderFixtures.LinearAssigned("iss-42", "ENG-42", "h-90", "usr-joi", "2026-12-18T10:05:00Z"));
        using var h = PollerHarness.For("linear", provider);
        var ct = TestContext.Current.CancellationToken;

        var polled = await h.Poller.Poll(h.Connection, EventKind.LinearIssueAssigned, Before, ct);
        var again = await h.Poller.Poll(h.Connection, EventKind.LinearIssueAssigned, Before, ct);

        Assert.True(polled.IsSuccess);
        var ev = Assert.Single(polled.Value.Events);
        Assert.Equal("linear:h-90:assigned:usr-joi", ev.DeliveryKey);
        Assert.Equal(EventKind.LinearIssueAssigned, ev.Kind);
        Assert.Equal("iss-42", ev.Fields["issueId"]);
        Assert.Equal("ENG-42", ev.Fields["identifier"]);
        Assert.Equal("team-eng", ev.Fields["teamId"]);
        Assert.Equal("ENG", ev.Fields["teamKey"]);
        Assert.Equal("usr-joi", ev.Fields["toAssigneeId"]);
        Assert.Equal("usr-joi", ev.Fields["currentAssigneeId"]);
        Assert.Equal("usr-sam", ev.Fields["fromAssigneeId"]);
        Assert.Equal("st-triage", ev.Fields["stateId"]);
        Assert.Equal("triage", ev.Fields["stateType"]);
        Assert.Equal("[\"lbl-bug\"]", ev.Fields["labelIds"]);
        Assert.Equal(ev.DeliveryKey, Assert.Single(again.Value.Events).DeliveryKey);
    }

    [Fact]
    public async Task Baseline_poll_for_assignments_emits_nothing_and_records_newest_cursor()
    {
        var provider = new FakeProvider();
        provider.AddLinearIssue(ProviderFixtures.LinearAssigned("iss-42", "ENG-42", "h-90", "usr-joi", "2026-12-18T10:05:00Z"));
        using var h = PollerHarness.For("linear", provider);

        var baseline = await h.Poller.Poll(h.Connection, EventKind.LinearIssueAssigned, cursor: null, TestContext.Current.CancellationToken);

        Assert.True(baseline.IsSuccess);
        Assert.Empty(baseline.Value.Events);
        Assert.Equal("2026-12-18T10:05:00Z", baseline.Value.NextCursor);
    }

    [Fact]
    public async Task Busy_issue_history_beyond_25_entries_paginates_so_assignment_event_is_not_dropped()
    {
        var provider = new FakeProvider();
        var start = DateTimeOffset.Parse("2026-12-18T10:00:00Z", CultureInfo.InvariantCulture);
        provider.AddLinearIssue(ProviderFixtures.LinearBusyHistoryWithAssignment("iss-busy", "ENG-99", totalEntries: 30, assignedAtIndex: 2, firstAt: start));
        using var h = PollerHarness.For("linear", provider);

        var polled = await h.Poller.Poll(h.Connection, EventKind.LinearIssueAssigned, Before, TestContext.Current.CancellationToken);

        Assert.True(polled.IsSuccess);
        Assert.False(polled.Value.Gap);
        var ev = Assert.Single(polled.Value.Events);
        Assert.Equal("linear:h-2:assigned:usr-joi", ev.DeliveryKey);
        Assert.True(provider.Requests.Count >= 2);
    }

    [Fact]
    public async Task Rate_limited_poll_keeps_cursor_and_next_poll_catches_up_without_loss()
    {
        var provider = new FakeProvider();
        provider.AddLinearIssue(ProviderFixtures.LinearAssigned("iss-43", "ENG-43", "h-91", "usr-joi", "2026-12-18T10:15:00Z"));
        provider.RateLimit(times: 1, retryAfter: TimeSpan.FromSeconds(30), HttpStatusCode.BadRequest,
            body: """{"errors":[{"message":"Rate limit exceeded","extensions":{"code":"RATELIMITED"}}]}""");
        using var h = PollerHarness.For("linear", provider);
        var ct = TestContext.Current.CancellationToken;

        var limited = await h.Poller.Poll(h.Connection, EventKind.LinearIssueAssigned, Before, ct);
        var recovered = await h.Poller.Poll(h.Connection, EventKind.LinearIssueAssigned, limited.Value.NextCursor, ct);

        Assert.True(limited.Value.RateLimited);
        Assert.Equal(Before, limited.Value.NextCursor);
        Assert.False(recovered.Value.RateLimited);
        Assert.Equal("linear:h-91:assigned:usr-joi", Assert.Single(recovered.Value.Events).DeliveryKey);
        Assert.Equal("2026-12-18T10:15:00Z", recovered.Value.NextCursor);
    }

    [Fact]
    public async Task Non_history_event_kinds_skip_history_pagination_on_busy_issues()
    {
        var provider = new FakeProvider();
        var start = DateTimeOffset.Parse("2026-12-18T10:00:00Z", CultureInfo.InvariantCulture);
        provider.AddLinearIssue(ProviderFixtures.LinearBusyHistoryWithAssignment("iss-busy", "ENG-99", totalEntries: 30, assignedAtIndex: 2, firstAt: start));
        using var h = PollerHarness.For("linear", provider);
        var ct = TestContext.Current.CancellationToken;

        var created = await h.Poller.Poll(h.Connection, EventKind.LinearIssueCreated, Before, ct);
        var comments = await h.Poller.Poll(h.Connection, EventKind.LinearCommentAdded, Before, ct);

        Assert.True(created.IsSuccess);
        Assert.False(created.Value.Gap);
        Assert.True(comments.IsSuccess);
        Assert.False(comments.Value.Gap);
        Assert.Equal(2, provider.Requests.Count);
    }

    [Fact]
    public async Task History_pagination_shares_one_page_cap_budget_across_all_busy_issues()
    {
        var provider = new FakeProvider();
        var start = DateTimeOffset.Parse("2026-12-18T10:00:00Z", CultureInfo.InvariantCulture);
        for (var i = 1; i <= 4; i++)
        {
            var num = i.ToString(CultureInfo.InvariantCulture);
            provider.AddLinearIssue(ProviderFixtures.LinearBusyHistoryWithAssignment("iss-busy-" + num, "ENG-20" + num, totalEntries: 30, assignedAtIndex: 2, firstAt: start));
        }

        using var h = PollerHarness.For("linear", provider, pageCap: 3);

        var polled = await h.Poller.Poll(h.Connection, EventKind.LinearIssueAssigned, Before, TestContext.Current.CancellationToken);

        Assert.True(polled.IsSuccess);
        Assert.True(polled.Value.Gap);
        Assert.Equal(3, provider.Requests.Count);
    }
}
