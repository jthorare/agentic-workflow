using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Aw.Kernel.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Linear;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Projects;

namespace Aw.Sindri.Ui.Tests.Projects;

/// <summary>
/// Real Projects &gt; Triage UI tests (#5249): live triage rows, tab badge count, Accept / Start bug-to-pr /
/// Snooze / Duplicate / Decline actions, On-Call Auto-Triage toggle, disconnected/empty/error states, and search.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class ProjectsTriageTests
{
    private const string PopulatedTriageJson =
        """{"connected":true,"viewer":{"id":"usr-joi","name":"Joi"},"writeEnabled":true,"feed":{"state":"ok","lastSyncedAt":"2026-12-18T00:00:00Z","code":null,"reread":null},"onCall":{"enabled":false,"configured":true,"assigneeId":"usr-joi","assigneeName":"Joi","bugLabelId":"lbl-bug","workflowSlug":"bug-to-pr","destinationSummary":"acme/api","lastBaselineAt":null},"items":[{"key":"SPL-301","record":"linear:issue/fxt-301","url":"https://linear.app/acme/issue/SPL-301","title":"Checkout crashes when coupon is removed twice","team":{"id":"team-spl","key":"SPL"},"state":{"id":"st-triage","name":"Triage","type":"triage"},"priority":1,"assignee":{"id":"usr-joi","name":"Joi"},"project":null,"cycle":null,"labels":[{"id":"lbl-bug","name":"Bug","color":"#d93f0b"}],"updatedAt":"2026-12-18T00:30:00Z","link":null,"pr":null},{"key":"SPL-302","record":"linear:issue/fxt-302","url":"https://linear.app/acme/issue/SPL-302","title":"Webhook retries drop idempotency header","team":{"id":"team-spl","key":"SPL"},"state":{"id":"st-triage","name":"Triage","type":"triage"},"priority":2,"assignee":null,"project":null,"cycle":null,"labels":[{"id":"lbl-bug","name":"Bug","color":"#d93f0b"}],"updatedAt":"2026-12-18T00:15:00Z","link":null,"pr":null}],"snoozedCount":1}""";

    private const string DisconnectedTriageJson =
        """{"connected":false,"viewer":null,"writeEnabled":false,"feed":{"state":"ok","lastSyncedAt":null,"code":null,"reread":null},"onCall":{"enabled":false,"configured":false,"assigneeId":null,"assigneeName":null,"bugLabelId":null,"workflowSlug":"bug-to-pr","destinationSummary":"No repo configured","lastBaselineAt":null},"items":[],"snoozedCount":0}""";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Populated_triage_shows_rows_live_tab_badge_and_starts_bug_to_pr()
    {
        var f = new ProjectsFixture();
        f.Server.LinearTriageAnswer = new RouteAnswer(HttpStatusCode.OK, PopulatedTriageJson);
        var page = await f.Shown(Token);
        page.SetView(ProjectView.Triage);

        Assert.True(page.IsTriageView);
        Assert.True(page.Triage.ShowRows);
        Assert.False(page.Triage.ShowClearEmpty);
        Assert.Equal(2, page.Tabs.Single(t => t.View == ProjectView.Triage).Count);
        Assert.Equal(["SPL-301", "SPL-302"], page.Triage.Rows.Select(r => r.Key), StringComparer.Ordinal);
        Assert.Equal("1 snoozed", page.Triage.SnoozedText);

        await page.Triage.Act(page.Triage.Rows[0], "accept_and_start", Token);

        var (key, body) = Assert.Single(f.Server.LinearTriageActions);
        Assert.Equal(("SPL-301", "accept_and_start"), (key, body.Action));
        Assert.True(Guid.TryParse(body.ClientId, out _));
        Assert.Contains("bug-to-pr", page.Triage.Notice, StringComparison.Ordinal);
        _ = Assert.Single(page.Triage.Rows);
        Assert.Equal(1, page.Tabs.Single(t => t.View == ProjectView.Triage).Count);
    }

    [Fact]
    public async Task Triage_actions_accept_snooze_duplicate_decline_and_error_keeps_rows()
    {
        var f = new ProjectsFixture();
        f.Server.LinearTriageAnswer = new RouteAnswer(HttpStatusCode.OK, PopulatedTriageJson);
        var page = await f.Shown(Token);
        page.SetView(ProjectView.Triage);

        f.Server.LinearTriageActAnswer = RouteAnswer.Problem(HttpStatusCode.Forbidden, "SND-AUTH-002", "Owner\u202E only\u001B[31m\u0007");
        await page.Triage.Act(page.Triage.Rows[0], "decline", Token);

        Assert.Equal("SPL-301: Owner only", page.Triage.Error);
        Assert.Equal(2, page.Triage.Rows.Count);

        f.Server.LinearTriageActAnswer = null;
        await page.Triage.Act(page.Triage.Rows[0], "snooze", Token);
        await page.Triage.Act(page.Triage.Rows[0], "duplicate", Token);

        Assert.Equal(["decline", "snooze", "duplicate"], f.Server.LinearTriageActions.Select(a => a.Body.Action), StringComparer.Ordinal);
        Assert.Empty(page.Triage.Rows);
        Assert.True(page.Triage.ShowClearEmpty);
    }

    [Fact]
    public async Task On_call_auto_triage_banner_toggles_between_off_and_on()
    {
        var f = new ProjectsFixture();
        f.Server.LinearTriageAnswer = new RouteAnswer(HttpStatusCode.OK, PopulatedTriageJson);
        var page = await f.Shown(Token);
        page.SetView(ProjectView.Triage);

        Assert.False(page.Triage.OnCallEnabled);
        Assert.Equal(("Off", "Turn on"), (page.Triage.OnCallBadge, page.Triage.OnCallToggleText));

        await page.Triage.ToggleOnCall(Token);
        Assert.True(page.Triage.OnCallEnabled);
        Assert.Equal(("On", "Turn off"), (page.Triage.OnCallBadge, page.Triage.OnCallToggleText));
        Assert.Contains("baselined", page.Triage.Notice, StringComparison.OrdinalIgnoreCase);

        await page.Triage.ToggleOnCall(Token);
        Assert.False(page.Triage.OnCallEnabled);
        Assert.Equal([true, false], f.Server.LinearTriageOnCallChanges);
    }

    [Fact]
    public async Task Disconnected_linear_shows_connect_linear_state_and_raises_connect()
    {
        var f = new ProjectsFixture();
        f.Server.LinearTriageAnswer = new RouteAnswer(HttpStatusCode.OK, DisconnectedTriageJson);
        var page = await f.Shown(Token);
        var connectClicks = 0;
        page.ConnectRequested += (_, _) => connectClicks++;
        page.SetView(ProjectView.Triage);

        Assert.True(page.Triage.ShowDisconnected);
        Assert.False(page.Triage.ShowClearEmpty);
        Assert.Equal("Connect Linear to triage issues", page.Triage.DisconnectedTitle);
        Assert.Equal(string.Empty, page.Triage.Notice);

        page.Triage.RequestConnect();
        Assert.Equal(1, connectClicks);
    }

    [Fact]
    public async Task Disconnecting_linear_clears_stale_action_notice()
    {
        var f = new ProjectsFixture();
        f.Server.LinearTriageAnswer = new RouteAnswer(HttpStatusCode.OK, PopulatedTriageJson);
        var page = await f.Shown(Token);
        page.SetView(ProjectView.Triage);
        await page.Triage.Act(page.Triage.Rows[0], "accept", Token);
        Assert.NotEmpty(page.Triage.Notice);

        f.Server.LinearTriageAnswer = new RouteAnswer(HttpStatusCode.OK, DisconnectedTriageJson);
        await page.Refresh(ProjectsFixture.Url, Token);

        Assert.True(page.Triage.ShowDisconnected);
        Assert.Equal(string.Empty, page.Triage.Notice);
    }

    [Fact]
    public async Task Search_filters_triage_rows_by_key_or_title()
    {
        var f = new ProjectsFixture();
        f.Server.LinearTriageAnswer = new RouteAnswer(HttpStatusCode.OK, PopulatedTriageJson);
        var page = await f.Shown(Token);
        page.SetView(ProjectView.Triage);

        page.SearchText = "webhook";

        var row = Assert.Single(page.Triage.Rows);
        Assert.Equal("SPL-302", row.Key);
        Assert.Equal("1 of 2", page.SearchCount);
        Assert.False(page.IsSearchEmpty);
        Assert.False(page.Triage.ShowClearEmpty);

        page.SearchText = "zzz-no-match";

        Assert.Empty(page.Triage.Rows);
        Assert.Equal("0 of 2", page.SearchCount);
        Assert.True(page.IsSearchEmpty);
        Assert.False(page.Triage.ShowClearEmpty);

        Assert.True(page.ClearSearch());
        Assert.Equal(2, page.Triage.Rows.Count);
        Assert.False(page.IsSearchEmpty);
        Assert.Equal(string.Empty, page.SearchCount);
    }

    [Fact]
    public async Task A_row_draws_its_title_labels_and_assignee_plain()
    {
        var f = new ProjectsFixture();
        f.Server.LinearTriageAnswer = new RouteAnswer(HttpStatusCode.OK, RawNames());
        var page = await f.Shown(Token);
        page.SetView(ProjectView.Triage);

        var row = page.Triage.Rows[0];

        Assert.Equal(("Pay ment", "Bug", "Sam Lee"), (row.Title, row.LabelsText, row.AssigneeText));
        Assert.Equal(("SPL-301 Pay ment", true), (row.RowName, row.MetaText.StartsWith("SPL · Sam Lee · ", StringComparison.Ordinal)));
    }

    [Theory]
    [InlineData("Pay\u202E ment")]
    [InlineData("B\u202Eug")]
    [InlineData("Sam\u202E Lee")]
    public async Task Search_looks_at_the_served_text(string typed)
    {
        var f = new ProjectsFixture();
        f.Server.LinearTriageAnswer = new RouteAnswer(HttpStatusCode.OK, RawNames());
        var page = await f.Shown(Token);
        page.SetView(ProjectView.Triage);

        page.SearchText = typed;

        Assert.Equal("SPL-301", Assert.Single(page.Triage.Rows).Key);
    }

    [Fact]
    public async Task The_on_call_line_draws_the_watched_name_plain()
    {
        var f = new ProjectsFixture();
        var queue = JsonNode.Parse(PopulatedTriageJson)!; // why: the constant is a JSON document
        queue["onCall"]!["enabled"] = true;
        queue["onCall"]!["assigneeName"] = "Sam\u202E Lee";
        f.Server.LinearTriageAnswer = new RouteAnswer(HttpStatusCode.OK, queue.ToJsonString());

        var page = await f.Shown(Token);

        Assert.StartsWith("Watching Sam Lee · ", page.Triage.OnCallSummary, StringComparison.Ordinal);
    }

    // The populated queue with a right-to-left override in the first issue's title, label and assignee.
    private static string RawNames()
    {
        var queue = JsonNode.Parse(PopulatedTriageJson)!; // why: the constant is a JSON document
        var first = queue["items"]![0]!;
        first["title"] = "Pay\u202E ment";
        first["labels"]![0]!["name"] = "B\u202Eug";
        first["assignee"]!["name"] = "Sam\u202E Lee";
        return queue.ToJsonString();
    }

    [Fact]
    public async Task Initial_non_404_load_error_shows_error_without_disconnected_card()
    {
        var f = new ProjectsFixture();
        f.Server.LinearTriageAnswer = RouteAnswer.Problem(HttpStatusCode.InternalServerError, "SND-LEDGER-001", "Ledger unavailable");
        var page = await f.Shown(Token);
        page.SetView(ProjectView.Triage);

        Assert.Contains("Ledger unavailable", page.Triage.Error, StringComparison.Ordinal);
        Assert.False(page.Triage.ShowDisconnected);
        Assert.False(page.Triage.ShowClearEmpty);
        Assert.False(page.Triage.ShowRows);
    }

    [Fact]
    public async Task Snooze_immediately_increments_snoozed_count_without_reload()
    {
        var f = new ProjectsFixture();
        f.Server.LinearTriageAnswer = new RouteAnswer(HttpStatusCode.OK, PopulatedTriageJson);
        var page = await f.Shown(Token);
        page.SetView(ProjectView.Triage);

        Assert.Equal("1 snoozed", page.Triage.SnoozedText);
        Assert.True(page.Triage.HasSnoozed);

        await page.Triage.Act(page.Triage.Rows[0], "snooze", Token);

        Assert.Equal("2 snoozed", page.Triage.SnoozedText);
        Assert.True(page.Triage.HasSnoozed);
    }

    [Fact]
    public async Task Row_action_raises_RowRemoved_with_former_row_index()
    {
        var f = new ProjectsFixture();
        f.Server.LinearTriageAnswer = new RouteAnswer(HttpStatusCode.OK, PopulatedTriageJson);
        var page = await f.Shown(Token);
        page.SetView(ProjectView.Triage);
        var removed = new List<int>();
        page.Triage.RowRemoved += (_, e) => removed.Add(e.Value);

        await page.Triage.Act(page.Triage.Rows[1], "accept", Token);
        await page.Triage.Act(page.Triage.Rows[0], "decline", Token);

        Assert.Equal([1, 0], removed);
    }

    [Fact]
    public async Task Triage_queue_contract_deserializes_null_label_color_and_nullable_fields()
    {
        const string ServerJson =
            """{"connected":true,"viewer":{"id":"usr-joi","name":"Joi"},"writeEnabled":false,"feed":{"state":"ok","lastSyncedAt":"2026-12-21T17:00:00Z","code":null,"reread":null},"onCall":{"enabled":false,"configured":false,"assigneeId":"usr-joi","assigneeName":"Joi","bugLabelId":null,"workflowSlug":"bug-to-pr","destinationSummary":"Ask owner (multiple repos)","lastBaselineAt":null},"items":[{"key":"FRN-8991","record":"linear:issue/11111111-2222-4333-8444-555555555555","url":null,"title":"Billing webhook stalls on empty payload","team":{"id":"team-frn","key":"FRN"},"state":{"id":"st-triage","name":"Triage","type":"triage"},"priority":2,"assignee":null,"project":null,"cycle":null,"labels":[{"id":"lbl-1","name":"lbl-1","color":null}],"updatedAt":"2026-12-21T16:45:00Z","link":null,"pr":null}],"snoozedCount":0}""";

        var options = AwJson.CreateOptions(SindriUiJsonContext.Resolver);
        var queue = AwJson.Deserialize<LinearTriageQueue>(Encoding.UTF8.GetBytes(ServerJson), options);

        Assert.True(queue.IsSuccess);
        var item = Assert.Single(queue.Value.Items);
        Assert.Null(item.Url);
        Assert.Null(item.Assignee);
        Assert.Null(item.Project);
        Assert.Null(item.Cycle);
        Assert.Null(item.Link);
        Assert.Null(item.Pr);
        var label = Assert.Single(item.Labels);
        Assert.Null(label.Color);

        var f = new ProjectsFixture();
        f.Server.LinearTriageAnswer = new RouteAnswer(HttpStatusCode.OK, ServerJson);
        var page = await f.Shown(Token);
        page.SetView(ProjectView.Triage);

        Assert.Equal(string.Empty, page.Triage.Error);
        Assert.True(page.Triage.ShowRows);
        var row = Assert.Single(page.Triage.Rows);
        Assert.Equal("FRN-8991", row.Key);
        Assert.Equal("lbl-1", row.LabelsText);
        Assert.Equal("Unassigned", row.AssigneeText);
    }

    [Fact]
    public async Task Send_to_board_action_dispatches_send_to_board_removes_row_and_shows_notice()
    {
        var f = new ProjectsFixture();
        f.Server.LinearTriageAnswer = new RouteAnswer(HttpStatusCode.OK, PopulatedTriageJson);
        var page = await f.Shown(Token);
        page.SetView(ProjectView.Triage);

        var first = page.Triage.Rows[0];
        Assert.Equal("→ Triage board", first.SendToBoardText);
        Assert.Equal("Send SPL-301 to Triage board", first.SendToBoardName);

        await page.Triage.Act(first, "send_to_board", Token);

        var (key, body) = Assert.Single(f.Server.LinearTriageActions);
        Assert.Equal(("SPL-301", "send_to_board"), (key, body.Action));
        Assert.True(Guid.TryParse(body.ClientId, out _));
        Assert.Equal("Added SPL-301 to Triage board (To Do)", page.Triage.Notice);
        var remaining = Assert.Single(page.Triage.Rows);
        Assert.Equal("SPL-302", remaining.Key);
        Assert.Equal(1, page.Tabs.Single(t => t.View == ProjectView.Triage).Count);
    }
}
