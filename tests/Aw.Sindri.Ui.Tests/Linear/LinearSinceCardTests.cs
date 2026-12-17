using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Linear;

namespace Aw.Sindri.Ui.Tests.Linear;

/// <summary>
/// The since-you-looked card (#2536 Part 2): fixed groups, one row per issue with every change on it, newest first, the words and chips a row carries,
/// the empty and error states, and one count everywhere. The clock stands at 2026-01-01T00:00Z; the "three" golden's changes are at 22:10, 23:30 and 23:40 the day before.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class LinearSinceCardTests
{
    private readonly LinearFixture _f = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static JsonObject Since(params (string Kind, string Key, string Title, string At, string? From, string? To)[] items)
    {
        var rows = new JsonArray();
        foreach (var (kind, key, title, at, from, to) in items)
        {
            rows.Add(new JsonObject { ["kind"] = kind, ["key"] = key, ["title"] = title, ["actor"] = null, ["at"] = at, ["from"] = from, ["to"] = to });
        }

        return new JsonObject { ["marker"] = "lin_08de48c5e9b68800", ["count"] = items.Length, ["items"] = rows };
    }

    private async Task<LinearWorkViewModel> ShownWith(JsonObject since)
    {
        _f.Server.LinearSinceAnswer = LinearFixture.Served(since);
        return await _f.Shown(Token);
    }

    [Fact]
    public async Task The_groups_are_Assigned_to_you_then_Moved_and_a_group_with_no_issue_is_left_out()
    {
        var work = await _f.Shown(Token);

        Assert.Equal(["Assigned to you", "Moved"], work.StripGroups.Select(g => g.Heading), StringComparer.Ordinal);
        Assert.Equal([["ENG-31"], ["ENG-12"]], work.StripGroups.Select(g => g.Rows.Select(r => r.Key).ToArray()));
    }

    [Fact]
    public async Task A_mention_alone_sits_in_Other()
    {
        var work = await ShownWith(Since(("mentioned", "OPS-40", "Rotate the staging deploy key", "2025-12-31T23:00:00Z", null, null)));

        Assert.Equal(["Other"], work.StripGroups.Select(g => g.Heading), StringComparer.Ordinal);
    }

    [Fact]
    public async Task An_issue_assigned_and_moved_is_one_row_in_Assigned_that_lists_both_changes_newest_first()
    {
        var work = await ShownWith(Since(
            ("assigned", "FRN-6177", "Retry budget", "2025-12-31T22:00:00Z", null, null),
            ("state", "FRN-6177", "Retry budget", "2025-12-31T23:00:00Z", "Todo", "In Progress")));

        var row = Assert.Single(work.StripRows);
        Assert.Equal((LinearSinceGroup.Assigned, "FRN-6177", 1), (row.Group, row.Detail, work.NewCount));
    }

    [Fact]
    public async Task Rows_run_newest_change_first_inside_each_group()
    {
        var work = await ShownWith(Since(
            ("mentioned", "A-1", "Old mention", "2025-12-31T10:00:00Z", null, null),
            ("mentioned", "A-3", "Newest mention", "2025-12-31T23:00:00Z", null, null),
            ("mentioned", "A-2", "Middle mention", "2025-12-31T18:00:00Z", null, null)));

        Assert.Equal(["A-3", "A-2", "A-1"], work.StripGroups.Single().Rows.Select(r => r.Key), StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_row_says_the_title_the_time_and_the_chips_the_list_knows()
    {
        var work = await _f.Shown(Token);

        var moved = work.StripRows.Single(r => string.Equals(r.Key, "ENG-12", StringComparison.Ordinal));
        Assert.Equal(
            ("Retry budget for the sync worker", "20m ago", "Todo → In Progress", "Urgent", "Sync worker", "JE"),
            (moved.Title, moved.TimeText, moved.StateChip, moved.PriorityChip, moved.Project, moved.Initials));
        Assert.Equal("ENG-12, Retry budget for the sync worker, moved from Todo to In Progress, Sam Lee mentioned you, 20m ago", moved.Name);
    }

    [Fact]
    public async Task Two_moves_on_one_issue_read_as_one_chip_from_the_first_state_to_the_last()
    {
        var work = await ShownWith(Since(
            ("state", "ZZZ-2", "Two moves", "2025-12-31T20:00:00Z", "Todo", "In Progress"),
            ("state", "ZZZ-2", "Two moves", "2025-12-31T23:00:00Z", "In Progress", "In Review")));

        var row = Assert.Single(work.StripRows);
        Assert.Equal(("Todo → In Review", "ZZZ-2"), (row.StateChip, row.Detail));
    }

    [Fact]
    public async Task A_move_away_and_back_shows_the_state_alone_and_says_how_often_it_moved()
    {
        var work = await ShownWith(Since(
            ("state", "ZZZ-3", "Away and back", "2025-12-31T20:00:00Z", "Todo", "In Progress"),
            ("state", "ZZZ-3", "Away and back", "2025-12-31T23:00:00Z", "In Progress", "Todo")));

        var row = Assert.Single(work.StripRows);
        Assert.Equal(("Todo", "ZZZ-3 · moved twice"), (row.StateChip, row.Detail));
    }

    [Fact]
    public async Task An_issue_the_list_does_not_hold_has_no_priority_project_or_initials_chip_and_no_blank_one()
    {
        var work = await ShownWith(Since(("state", "ZZZ-1", "Not in the list", "2025-12-31T23:00:00Z", "Todo", "Done")));

        var row = Assert.Single(work.StripRows);
        Assert.Equal((false, false, false, true), (row.HasPriorityChip, row.HasProject, row.HasInitials, row.HasStateChip));
    }

    [Fact]
    public async Task The_second_line_is_the_key_and_only_what_the_chips_do_not_show()
    {
        var work = await _f.Shown(Token);

        Assert.Equal("ENG-31", work.StripRows.Single(r => string.Equals(r.Key, "ENG-31", StringComparison.Ordinal)).Detail);   // assigned to you: the group says it
        Assert.Equal("ENG-12 · Sam Lee mentioned you", work.StripRows.Single(r => string.Equals(r.Key, "ENG-12", StringComparison.Ordinal)).Detail);   // the move is the state chip
    }

    [Fact]
    public async Task The_assignee_shows_as_initials_outside_Assigned_to_you_and_not_inside_it()
    {
        var work = await _f.Shown(Token);

        var assigned = work.StripRows.Single(r => r.Group == LinearSinceGroup.Assigned);
        var moved = work.StripRows.Single(r => r.Group == LinearSinceGroup.Moved);
        Assert.Equal((false, true, "JE"), (assigned.HasInitials, moved.HasInitials, moved.Initials));
    }

    [Fact]
    public async Task Only_an_Urgent_priority_is_flagged()
    {
        var work = await _f.Shown(Token);

        var urgent = work.StripRows.Single(r => string.Equals(r.Key, "ENG-12", StringComparison.Ordinal));
        var high = work.StripRows.Single(r => string.Equals(r.Key, "ENG-31", StringComparison.Ordinal));
        Assert.Equal(("Urgent", true, "High", false), (urgent.PriorityChip, urgent.IsUrgent, high.PriorityChip, high.IsUrgent));
    }

    [Fact]
    public async Task A_group_shows_five_rows_and_Show_all_expands_it_and_Show_fewer_folds_it_back()
    {
        var work = await ShownWith(Since(
            ("mentioned", "A-1", "Mention 1", "2025-12-31T11:00:00Z", null, null),
            ("mentioned", "A-2", "Mention 2", "2025-12-31T12:00:00Z", null, null),
            ("mentioned", "A-3", "Mention 3", "2025-12-31T13:00:00Z", null, null),
            ("mentioned", "A-4", "Mention 4", "2025-12-31T14:00:00Z", null, null),
            ("mentioned", "A-5", "Mention 5", "2025-12-31T15:00:00Z", null, null),
            ("mentioned", "A-6", "Mention 6", "2025-12-31T16:00:00Z", null, null),
            ("mentioned", "A-7", "Mention 7", "2025-12-31T17:00:00Z", null, null)));
        var group = work.StripGroups.Single();

        Assert.Equal((7, 5, true, "Show all"), (group.Rows.Count, group.ShownRows.Count, group.HasMore, group.ToggleText));
        group.Toggle();
        Assert.Equal((7, "Show fewer"), (group.ShownRows.Count, group.ToggleText));
        group.Toggle();
        Assert.Equal((5, "Show all"), (group.ShownRows.Count, group.ToggleText));
    }

    [Fact]
    public async Task A_group_opened_with_Show_all_stays_open_when_the_changes_are_read_again()
    {
        var since = Since(
            ("mentioned", "A-1", "Mention 1", "2025-12-31T11:00:00Z", null, null),
            ("mentioned", "A-2", "Mention 2", "2025-12-31T12:00:00Z", null, null),
            ("mentioned", "A-3", "Mention 3", "2025-12-31T13:00:00Z", null, null),
            ("mentioned", "A-4", "Mention 4", "2025-12-31T14:00:00Z", null, null),
            ("mentioned", "A-5", "Mention 5", "2025-12-31T15:00:00Z", null, null),
            ("mentioned", "A-6", "Mention 6", "2025-12-31T16:00:00Z", null, null));
        var work = await ShownWith(since);
        work.StripGroups.Single().Toggle();

        await work.Refresh(LinearFixture.Url, Token);

        var group = work.StripGroups.Single();
        Assert.Equal((6, "Show fewer"), (group.ShownRows.Count, group.ToggleText));
    }

    [Fact]
    public async Task A_group_of_five_or_fewer_has_no_Show_all()
    {
        var work = await _f.Shown(Token);

        Assert.All(work.StripGroups, g => Assert.False(g.HasMore));
    }

    [Fact]
    public async Task While_the_connect_card_shows_the_Linear_tab_has_no_count()
    {
        _f.Mine = RouteAnswer.Api("linear-issues", "not-connected");
        _f.Teams = RouteAnswer.Api("linear-issues", "not-connected");

        var work = await _f.Shown(Token);

        Assert.Equal((true, "Linear", "Linear"), (work.ShowsConnect, work.LinearTabText, work.LinearTabName));
    }

    [Fact]
    public async Task A_title_of_sixty_characters_or_more_is_kept_whole_for_the_view_to_trim()
    {
        var title = new string('x', 80);

        var work = await ShownWith(Since(("assigned", "ENG-31", title, "2025-12-31T23:00:00Z", null, null)));

        Assert.Equal(title, work.StripRows.Single().Title);
    }

    [Fact]
    public async Task The_header_the_tab_and_the_rows_say_the_same_number()
    {
        var work = await _f.Shown(Token);

        Assert.Equal((2, 2, "Since you last looked, 2 items", "Linear · 2 new"), (work.NewCount, work.StripRows.Count, work.StripName, work.LinearTabText));
    }

    [Fact]
    public async Task Nothing_new_says_so_and_after_Mark_all_seen_says_when_the_newest_change_you_saw_was()
    {
        var work = await _f.Shown(Token);
        await work.MarkAllSeen();
        _f.Server.LinearSinceAnswer = RouteAnswer.Api("linear-since", "empty");
        await work.Refresh(LinearFixture.Url, Token);

        Assert.Equal((true, false, "Nothing new since you last looked"), (work.ShowsNothingNew, work.HasNew, work.NothingNewText));
        Assert.EndsWith(" ago", work.NothingNewWhen, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Nothing_new_with_no_marker_yet_has_no_time_to_say()
    {
        _f.Server.LinearSinceAnswer = RouteAnswer.Api("linear-since", "empty");

        var work = await _f.Shown(Token);

        Assert.Equal((true, string.Empty), (work.ShowsNothingNew, work.NothingNewWhen));
    }

    private static RouteAnswer FeedFailing(string code)
    {
        var mine = LinearFixture.Golden("mine");
        mine["feed"] = new JsonObject { ["state"] = "failing", ["lastSyncedAt"] = "2025-12-31T22:05:00.0000000Z", ["code"] = code, ["reread"] = null };
        return LinearFixture.Served(mine);
    }

    [Fact]
    public async Task A_feed_that_failed_with_a_refused_key_shows_the_Reconnect_card_with_the_reason_in_words()
    {
        _f.Mine = FeedFailing("SND-CONTEXT-071");

        var work = await _f.Shown(Token);

        Assert.Equal((true, true, false, false, "Linear refused the key. It may have expired or been revoked."), (work.ShowsStrip, work.StripNeedsReconnect, work.StripFeedFailing, work.ShowsNothingNew, work.StripReason));
    }

    [Theory]
    [InlineData("SND-CONTEXT-010", "Linear is rate-limiting Sindri or is down. Sindri keeps trying.")]
    [InlineData("SND-CONTEXT-072", "Linear sent a reply Sindri couldn't read.")]
    public async Task Any_other_feed_failure_shows_the_reason_and_Retry_and_no_Reconnect(string code, string reason)
    {
        _f.Mine = FeedFailing(code);

        var work = await _f.Shown(Token);

        Assert.Equal((true, false, true, reason), (work.ShowsStrip, work.StripNeedsReconnect, work.StripFeedFailing, work.StripReason));
    }

    [Fact]
    public async Task A_failed_read_of_the_changes_is_its_own_small_state_with_Retry_and_no_Reconnect()
    {
        _f.Server.LinearSinceAnswer = RouteAnswer.Problem(System.Net.HttpStatusCode.ServiceUnavailable, "SND-LINEAR-001", "The store can't be read.");

        var work = await _f.Shown(Token);

        Assert.Equal((true, true, false, false, false), (work.ShowsStrip, work.StripFailed, work.StripNeedsReconnect, work.StripFeedFailing, work.ShowsNothingNew));
    }

    [Fact]
    public async Task A_failed_read_of_the_changes_says_why_under_the_line()
    {
        _f.Server.LinearSinceAnswer = RouteAnswer.Problem(System.Net.HttpStatusCode.ServiceUnavailable, "SND-LINEAR-001", "The store can't be read.");

        var work = await _f.Shown(Token);

        Assert.Equal(("Couldn't load what changed", "The store can't be read. · SND-LINEAR-001"), (work.StripReason, work.StripDetail));
    }

    [Fact]
    public async Task A_card_that_loaded_has_no_failure_detail()
    {
        var work = await _f.Shown(Token);

        Assert.Equal(string.Empty, work.StripDetail);
    }

    private async Task Reread(LinearWorkViewModel work, JsonObject since)
    {
        _f.Server.LinearSinceAnswer = LinearFixture.Served(since);
        await work.Refresh(LinearFixture.Url, Token);
    }

    [Fact]
    public async Task A_re_read_keeps_the_group_and_the_rows_of_unchanged_issues_and_replaces_only_the_changed_row()
    {
        var work = await ShownWith(Since(
            ("assigned", "ENG-1", "One", "2025-12-31T23:00:00Z", null, null),
            ("assigned", "ENG-2", "Two", "2025-12-31T22:00:00Z", null, null),
            ("mentioned", "OPS-9", "Nine", "2025-12-31T21:00:00Z", null, null)));
        var assigned = work.StripGroups[0];
        var other = work.StripGroups[1];
        var one = assigned.Rows[0];
        var two = assigned.Rows[1];

        await Reread(work, Since(
            ("assigned", "ENG-1", "One", "2025-12-31T23:00:00Z", null, null),
            ("assigned", "ENG-2", "Two", "2025-12-31T23:30:00Z", null, null),   // a newer change: this row is replaced
            ("mentioned", "OPS-9", "Nine", "2025-12-31T21:00:00Z", null, null)));

        Assert.Same(assigned, work.StripGroups[0]);
        Assert.Same(other, work.StripGroups[1]);
        Assert.Same(one, work.StripGroups[0].ShownRows.Single(r => string.Equals(r.Key, "ENG-1", StringComparison.Ordinal)));
        Assert.NotSame(two, work.StripGroups[0].ShownRows.Single(r => string.Equals(r.Key, "ENG-2", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task A_group_the_owner_opened_stays_open_and_is_the_same_group_after_a_re_read()
    {
        var items = Enumerable.Range(1, 6).Select(i => ("assigned", "ENG-" + i.ToString(System.Globalization.CultureInfo.InvariantCulture), "T", "2025-12-31T23:00:00Z", (string?)null, (string?)null)).ToArray();
        var work = await ShownWith(Since(items));
        var group = work.StripGroups[0];
        group.Toggle();

        await Reread(work, Since(items));

        Assert.Same(group, work.StripGroups[0]);
        Assert.Equal((true, 6, "Show fewer"), (group.IsExpanded, group.ShownRows.Count, group.ToggleText));
    }

    [Fact]
    public async Task An_issue_that_moves_to_another_group_leaves_the_old_one_and_an_emptied_group_is_removed()
    {
        var work = await ShownWith(Since(("state", "ENG-7", "Seven", "2025-12-31T22:00:00Z", "Todo", "In Progress")));
        Assert.Equal(["Moved"], work.StripGroups.Select(g => g.Heading), StringComparer.Ordinal);

        await Reread(work, Since(
            ("state", "ENG-7", "Seven", "2025-12-31T22:00:00Z", "Todo", "In Progress"),
            ("assigned", "ENG-7", "Seven", "2025-12-31T23:00:00Z", null, null)));

        Assert.Equal(["Assigned to you"], work.StripGroups.Select(g => g.Heading), StringComparer.Ordinal);
        Assert.Equal(["ENG-7"], work.StripGroups[0].Rows.Select(r => r.Key), StringComparer.Ordinal);
        Assert.Equal(["ENG-7"], work.StripRows.Select(r => r.Key), StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_group_that_appears_is_inserted_in_its_fixed_place()
    {
        var work = await ShownWith(Since(
            ("assigned", "ENG-1", "One", "2025-12-31T23:00:00Z", null, null),
            ("mentioned", "OPS-9", "Nine", "2025-12-31T21:00:00Z", null, null)));
        var assigned = work.StripGroups[0];
        var other = work.StripGroups[1];

        await Reread(work, Since(
            ("assigned", "ENG-1", "One", "2025-12-31T23:00:00Z", null, null),
            ("state", "ENG-5", "Five", "2025-12-31T22:00:00Z", "Todo", "Done"),
            ("mentioned", "OPS-9", "Nine", "2025-12-31T21:00:00Z", null, null)));

        Assert.Equal(["Assigned to you", "Moved", "Other"], work.StripGroups.Select(g => g.Heading), StringComparer.Ordinal);
        Assert.Same(assigned, work.StripGroups[0]);
        Assert.Same(other, work.StripGroups[2]);
    }

    [Fact]
    public async Task A_kept_row_says_how_long_ago_as_of_the_latest_read()
    {
        var since = Since(("assigned", "ENG-1", "One", "2025-12-31T23:00:00Z", null, null));
        var work = await ShownWith(since);
        var row = work.StripRows[0];
        var beforeTime = row.TimeText;

        _f.Clock.Advance(TimeSpan.FromHours(3));
        await Reread(work, since);

        Assert.Same(row, work.StripRows[0]);
        Assert.NotEqual(beforeTime, row.TimeText, StringComparer.Ordinal);
        Assert.Contains(row.TimeText, row.Name, StringComparison.Ordinal);
        Assert.DoesNotContain(beforeTime, row.Name, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Reconnect_asks_for_the_Connections_page()
    {
        var work = await _f.Shown(Token);
        var asked = 0;
        work.ConnectRequested += (_, _) => asked++;

        work.Reconnect();

        Assert.Equal(1, asked);
    }

    [Fact]
    public async Task Not_connected_shows_no_card_and_disables_New_issue_with_the_reason()
    {
        _f.Mine = RouteAnswer.Api("linear-issues", "not-connected");
        _f.Teams = RouteAnswer.Api("linear-issues", "not-connected");

        var work = await _f.Shown(Token);

        Assert.Equal((false, false, "Connect Linear first: New issue needs a Linear connection."), (work.ShowsStrip, work.CanCreate, work.CreateTip));
    }

    [Fact]
    public async Task New_issue_is_enabled_while_Linear_is_connected()
    {
        var work = await _f.Shown(Token);

        Assert.True(work.CanCreate);
        Assert.Null(work.CreateTip);
    }

    [Fact]
    public async Task The_card_is_hidden_on_an_older_Sindri_that_has_no_changes_feed()
    {
        _f.Server.LinearSinceAnswer = new RouteAnswer(System.Net.HttpStatusCode.NotFound, string.Empty);

        var work = await _f.Shown(Token);

        Assert.Equal((false, false), (work.ShowsStrip, work.ShowsNothingNew));
    }

    [Fact]
    public async Task Rows_pick_up_the_list_when_it_arrives_after_the_changes()
    {
        var work = _f.Work();
        work.Choose(linear: true);
        await work.Refresh(LinearFixture.Url, Token);   // Work not shown: the changes are read, the list is not
        var row = work.StripRows.Single(r => string.Equals(r.Key, "ENG-31", StringComparison.Ordinal));
        Assert.Equal(string.Empty, row.PriorityChip);

        work.SetShown(shown: true);
        await work.CatchUp;

        Assert.Equal("High", row.PriorityChip);
    }

    // #5228: the row is one line (key, title, what changed, when), so the key and the note are two columns of their own.
    [Fact]
    public async Task A_row_keeps_its_key_and_its_note_apart_and_a_row_with_nothing_more_to_say_has_no_note()
    {
        var work = await _f.Shown(Token);

        var assigned = work.StripRows.Single(r => string.Equals(r.Key, "ENG-31", StringComparison.Ordinal));
        var moved = work.StripRows.Single(r => string.Equals(r.Key, "ENG-12", StringComparison.Ordinal));
        Assert.Equal((string.Empty, false, "Sam Lee mentioned you", true), (assigned.Note, assigned.HasNote, moved.Note, moved.HasNote));
    }

    [Fact]
    public async Task A_round_trip_says_how_often_it_moved_in_the_note()
    {
        var work = await ShownWith(Since(
            ("state", "ZZZ-3", "Away and back", "2025-12-31T20:00:00Z", "Todo", "In Progress"),
            ("state", "ZZZ-3", "Away and back", "2025-12-31T23:00:00Z", "In Progress", "Todo")));

        Assert.Equal("moved twice", Assert.Single(work.StripRows).Note);
    }

    [Fact]
    public async Task A_group_with_no_transition_priority_project_or_assignee_gives_those_columns_back()
    {
        var work = await ShownWith(Since(
            ("mentioned", "ZZZ-1", "Not in the list", "2025-12-31T23:00:00Z", null, null),
            ("mentioned", "ZZZ-2", "Not in the list either", "2025-12-31T22:00:00Z", null, null)));

        Assert.All(work.StripRows, r => Assert.Equal(new LinearSinceColumns(State: false, Note: true, Priority: false, Project: false, Assignee: false), r.Columns));
    }

    [Fact]
    public async Task Every_row_of_a_group_keeps_room_for_a_column_one_of_them_fills_so_the_columns_line_up()
    {
        var work = await ShownWith(Since(
            ("state", "ZZZ-1", "Moved and mentioned", "2025-12-31T23:00:00Z", "Todo", "Done"),
            ("mentioned", "ZZZ-1", "Moved and mentioned", "2025-12-31T22:00:00Z", null, null),
            ("state", "ZZZ-2", "Only moved", "2025-12-31T21:00:00Z", "Todo", "Done")));

        var onlyMoved = work.StripRows.Single(r => string.Equals(r.Key, "ZZZ-2", StringComparison.Ordinal));
        Assert.Equal((false, true, true), (onlyMoved.HasNote, onlyMoved.Columns.Note, onlyMoved.Columns.State));
        _ = Assert.Single(work.StripRows.Select(r => r.Columns).Distinct());
    }

    [Fact]
    public async Task Two_groups_answer_for_themselves_on_which_columns_show()
    {
        var work = await _f.Shown(Token);

        var assigned = work.StripRows.Single(r => r.Group == LinearSinceGroup.Assigned);
        var moved = work.StripRows.Single(r => r.Group == LinearSinceGroup.Moved);
        Assert.Equal((false, false, true, true), (assigned.Columns.Note, assigned.Columns.Assignee, moved.Columns.Note, moved.Columns.Assignee));
    }

    [Fact]
    public async Task Show_all_brings_back_a_column_that_only_a_row_past_the_first_five_fills()
    {
        var work = await ShownWith(Since(
            ("state", "A-6", "Move 6", "2025-12-31T16:00:00Z", "Todo", "Done"),
            ("state", "A-5", "Move 5", "2025-12-31T15:00:00Z", "Todo", "Done"),
            ("state", "A-4", "Move 4", "2025-12-31T14:00:00Z", "Todo", "Done"),
            ("state", "A-3", "Move 3", "2025-12-31T13:00:00Z", "Todo", "Done"),
            ("state", "A-2", "Move 2", "2025-12-31T12:00:00Z", "Todo", "Done"),
            ("state", "A-1", "Move 1", "2025-12-31T11:00:00Z", "Todo", "Done"),
            ("mentioned", "A-1", "Move 1", "2025-12-31T10:00:00Z", null, null)));
        var group = work.StripGroups.Single();
        Assert.All(group.ShownRows, r => Assert.False(r.Columns.Note));

        group.Toggle();

        Assert.Equal(6, group.ShownRows.Count);
        Assert.All(group.ShownRows, r => Assert.True(r.Columns.Note));
    }

    [Fact]
    public async Task A_group_header_says_its_count_of_the_card_total_and_what_Mark_all_seen_covers()
    {
        var work = await _f.Shown(Token);

        var group = work.StripGroups[0];
        Assert.Equal(("Assigned to you", "1", "of 2", "1 of 2 items", "Mark all seen covers all 2"), (group.Heading, group.Count, group.Of, group.CountName, group.Covers));
    }

    [Fact]
    public async Task A_group_that_is_the_whole_card_has_no_of_total()
    {
        var work = await ShownWith(Since(("mentioned", "OPS-40", "Rotate the staging deploy key", "2025-12-31T23:00:00Z", null, null)));

        var group = work.StripGroups.Single();
        Assert.Equal(("1", string.Empty, "1 item", "Mark all seen covers all 1"), (group.Count, group.Of, group.CountName, group.Covers));
    }

    [Fact]
    public async Task The_accessible_name_of_a_row_still_says_the_key_the_title_every_change_and_the_time()
    {
        var work = await ShownWith(Since(
            ("assigned", "FRN-6177", "Retry budget", "2025-12-31T22:00:00Z", null, null),
            ("state", "FRN-6177", "Retry budget", "2025-12-31T23:00:00Z", "Todo", "In Progress")));

        var name = Assert.Single(work.StripRows).Name;
        Assert.StartsWith("FRN-6177, Retry budget, ", name, StringComparison.Ordinal);
        Assert.Contains("moved from Todo to In Progress", name, StringComparison.Ordinal);
        Assert.EndsWith(", 1h ago", name, StringComparison.Ordinal);
    }
}
