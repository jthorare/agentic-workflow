using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;

namespace Aw.Sindri.Ui.Frames.Panels.Tests.Views;

/// <summary>The Work > Linear "Since you last looked" card in the window at 900 px (#2536): the card header with its one action, grouped rows with a long title that trims, and the empty and error states.</summary>
[Lane(TestLane.Integration)]
public sealed class LinearSinceCardFramesTests : FrameHost
{
    private static string LongTitle => "Retry budget for the sync worker: cap the retries at five per hour, log each one, and stop paging the owner at night";

    private static readonly string[] _chipSlots = ["LinearSinceRowState", "LinearSinceRowPriority", "LinearSinceRowProject"];

    private async Task<(Ui.Views.Shell.ShellWindow Window, ViewModels.Shell.ShellViewModel Shell)> OnLinear(string? since = null, double width = 900)
    {
        if (since is not null)
        {
            Server.LinearSinceAnswer = new RouteAnswer(System.Net.HttpStatusCode.OK, since);
        }

        var (window, shell) = await Connected(width: width, height: 700);
        shell.GoTo(PageId.Work);
        shell.Linear.Choose(linear: true);
        await Until(window, () => Visible(window, "LinearStrip"), "the card never showed");
        return (window, shell);
    }

    private static string ThreeWithALongTitle()
    {
        var since = JsonNode.Parse(GoldenFiles.Api("linear-since", "three"))!.AsObject();   // why: the golden is a JSON object
        foreach (var item in since["items"]!.AsArray())
        {
            if (string.Equals(item!["key"]!.GetValue<string>(), "ENG-31", StringComparison.Ordinal))
            {
                item["title"] = LongTitle;
            }
        }

        return since.ToJsonString();
    }

    [Fact]
    public Task The_card_header_carries_the_count_and_one_Mark_all_seen_action_on_its_right() => OnUi(async () =>
    {
        var (window, _) = await OnLinear(ThreeWithALongTitle());

        var card = Named<Border>(window, "LinearStrip");
        var markAll = Named<Button>(window, "LinearStripMarkAllSeen");
        Assert.Equal("Since you last looked, 2 items", AutomationProperties.GetName(card));
        Assert.Equal("Mark all seen", markAll.Content);
        Assert.True(markAll.TranslatePoint(new Point(markAll.Bounds.Width, 0), card)!.Value.X <= card.Bounds.Width, "the action is inside the card");
        Assert.True(markAll.TranslatePoint(default, card)!.Value.X > card.Bounds.Width / 2, "the action sits at the right");
        Frame(window, "linear-since-900", "l2536-");
    });

    [Fact]
    public Task A_row_keeps_its_time_and_chips_inside_the_card_and_trims_a_long_title_at_900_px() => OnUi(async () =>
    {
        var (window, _) = await OnLinear(ThreeWithALongTitle());
        Settle(window);

        var card = Named<Border>(window, "LinearStrip");
        var rows = window.GetVisualDescendants().OfType<Border>().Where(b => b.Name == "LinearSinceRowFrame").ToList();
        Assert.Equal(2, rows.Count);
        foreach (var row in rows)
        {
            var right = row.TranslatePoint(new Point(row.Bounds.Width, 0), card)!.Value.X;
            Assert.True(right <= card.Bounds.Width + 0.5, "a row never runs past the card");
        }

        var title = window.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "LinearSinceRowTitle" && t.Text == LongTitle);
        Assert.Equal(TextTrimming.CharacterEllipsis, title.TextTrimming);
        Assert.True(title.TranslatePoint(new Point(title.Bounds.Width, 0), card)!.Value.X <= card.Bounds.Width, "the title ends inside the card");
        foreach (var time in window.GetVisualDescendants().OfType<TextBlock>().Where(t => t.Name == "LinearSinceRowTime"))
        {
            Assert.True(time.IsEffectivelyVisible && time.Bounds.Width > 0, "the time shows on every row");
        }
    });

    // Both issues moved: one group, and the list knows both, so every chip shows on both rows.
    private static string TwoMovedIssuesTheListKnows() => new JsonObject
    {
        ["marker"] = "lin_08de48c5e9b68800",
        ["count"] = 2,
        ["items"] = new JsonArray(
            new JsonObject { ["kind"] = "state", ["key"] = "ENG-31", ["title"] = "Short", ["actor"] = null, ["at"] = "2025-12-31T23:00:00Z", ["from"] = "Todo", ["to"] = "In Progress" },
            new JsonObject { ["kind"] = "state", ["key"] = "ENG-12", ["title"] = LongTitle, ["actor"] = null, ["at"] = "2025-12-31T22:00:00Z", ["from"] = "In Progress", ["to"] = "In Review" }),
    }.ToJsonString();

    // Columns line up between the rows of a group (#5228); two groups may show different columns, each gives back what none of its rows fills.
    [Fact]
    public Task The_state_priority_and_project_chips_of_two_rows_of_a_group_line_up_at_1280_px() => OnUi(async () =>
    {
        var (window, _) = await OnLinear(TwoMovedIssuesTheListKnows(), width: 1280);
        Settle(window);

        var card = Named<Border>(window, "LinearStrip");
        foreach (var slot in _chipSlots)
        {
            var xs = window.GetVisualDescendants().OfType<Border>().Where(b => b.Name == slot && b.IsEffectivelyVisible).Select(b => Math.Round(b.TranslatePoint(default, card)!.Value.X, 1, MidpointRounding.AwayFromZero)).ToList();
            Assert.True(xs.Count >= 2, slot + " shows on two rows");
            _ = Assert.Single(xs.Distinct());
        }

        Frame(window, "linear-since-1280", "l2536-");
    });

    // #5228: `assigned` issues in "Assigned to you" (every third one also moved, so the group has transitions) and `moved` in "Moved"; short and long titles in turn.
    private static string Many(int assigned, int moved, bool transitions = true)
    {
        var items = new JsonArray();
        var at = new DateTimeOffset(2025, 12, 31, 23, 0, 0, TimeSpan.Zero);
        for (var i = 1; i <= assigned + moved; i++)
        {
            var n = i.ToString(System.Globalization.CultureInfo.InvariantCulture);
            var key = (i <= assigned ? "ENG-" : "OPS-") + (1000 + i).ToString(System.Globalization.CultureInfo.InvariantCulture);
            var title = (i % 2 == 0 ? LongTitle : "Fix typo") + " " + n;
            var when = at.AddMinutes(-i).ToString("yyyy-MM-ddTHH:mm:ssZ", System.Globalization.CultureInfo.InvariantCulture);
            if (i <= assigned)
            {
                items.Add(new JsonObject { ["kind"] = "assigned", ["key"] = key, ["title"] = title, ["actor"] = null, ["at"] = when, ["from"] = null, ["to"] = null });
            }

            if (i > assigned || (transitions && i % 3 == 0))
            {
                items.Add(new JsonObject { ["kind"] = "state", ["key"] = key, ["title"] = title, ["actor"] = null, ["at"] = when, ["from"] = "Todo", ["to"] = "In Progress" });
            }
        }

        return new JsonObject { ["marker"] = "lin_08de48c5e9b68800", ["count"] = items.Count, ["items"] = items }.ToJsonString();
    }

    private static readonly string[] _rowParts =
        ["LinearSinceRowKey", "LinearSinceRowTitle", "LinearSinceRowState", "LinearSinceRowNote", "LinearSinceRowTime", "LinearSinceRowPriority", "LinearSinceRowProject", "LinearSinceRowAvatar"];

    private static List<Border> Rows(Window window) => [.. window.GetVisualDescendants().OfType<Border>().Where(b => b.Name == "LinearSinceRowFrame" && b.IsEffectivelyVisible)];

    private static Control? Part(Border row, string name) => row.GetVisualDescendants().OfType<Control>().FirstOrDefault(c => c.Name == name && c.IsEffectivelyVisible);

    private static Rect In(Control part, Visual within) => new(part.TranslatePoint(default, within)!.Value, part.Bounds.Size);

    // Every visible part of every row lies inside its row and inside the card, and no two parts of a row share a pixel.
    private static void AssertNothingOverlapsOrLeavesItsRow(Window window)
    {
        var card = Named<Border>(window, "LinearStrip");
        var rows = Rows(window);
        Assert.NotEmpty(rows);
        foreach (var row in rows)
        {
            var parts = _rowParts.Select(n => Part(row, n)).OfType<Control>().Select(p => (p.Name, Rect: In(p, row))).ToList();
            Assert.Contains(parts, p => p.Name == "LinearSinceRowKey");
            Assert.Contains(parts, p => p.Name == "LinearSinceRowTitle" && p.Rect.Width >= 100);
            Assert.Contains(parts, p => p.Name == "LinearSinceRowTime" && p.Rect.Width > 0);
            foreach (var (name, rect) in parts)
            {
                Assert.True(rect.X >= -0.5 && rect.Y >= -0.5 && rect.Right <= row.Bounds.Width + 0.5 && rect.Bottom <= row.Bounds.Height + 0.5, name + " leaves its row: " + rect);
            }

            for (var a = 0; a < parts.Count; a++)
            {
                for (var b = a + 1; b < parts.Count; b++)
                {
                    Assert.False(parts[a].Rect.Deflate(0.5).Intersects(parts[b].Rect.Deflate(0.5)), parts[a].Name + " overlaps " + parts[b].Name + ": " + parts[a].Rect + " and " + parts[b].Rect);
                }
            }

            Assert.True(In(row, card).Right <= card.Bounds.Width + 0.5, "a row never runs past the card");
        }
    }

    [Theory]
    [InlineData(1728)]
    [InlineData(1280)]
    public Task At_a_desktop_width_a_row_is_one_line_with_the_key_the_title_the_transition_and_the_time_side_by_side(double width) => OnUi(async () =>
    {
        var (window, _) = await OnLinear(Many(assigned: 4, moved: 2), width);
        Settle(window);

        AssertNothingOverlapsOrLeavesItsRow(window);
        var rows = Rows(window);
        Assert.Equal(6, rows.Count);
        foreach (var row in rows)
        {
            Assert.False(row.GetVisualDescendants().OfType<Ui.Views.Linear.SinceRowPanel>().Single().IsWrapped, "the row is one line");
            var (key, title, time) = (In(Part(row, "LinearSinceRowKey")!, row), In(Part(row, "LinearSinceRowTitle")!, row), In(Part(row, "LinearSinceRowTime")!, row));
            Assert.True(key.Right <= title.X && title.Right <= time.X, "key, title, time run left to right");
            Assert.True(Math.Abs(key.Center.Y - title.Center.Y) <= 2 && Math.Abs(time.Center.Y - title.Center.Y) <= 2, "key, title and time share one line");
            Assert.True(time.X - title.Right <= 200, string.Create(System.Globalization.CultureInfo.InvariantCulture, $"the time is {time.X - title.Right} px from the title column"));
            if (Part(row, "LinearSinceRowState") is { } state)
            {
                var chip = In(state, row);
                Assert.True(chip.X - title.Right <= 16 && time.X - chip.Right <= 168, "the transition sits between the title and the time");
            }
        }

        Frame(window, string.Create(System.Globalization.CultureInfo.InvariantCulture, $"linear-since-compact-{width}"), "l5228-");
    });

    [Theory]
    [InlineData(1728)]
    [InlineData(1000)]
    public Task Short_and_long_titles_of_a_group_keep_their_columns_in_line_and_a_long_title_trims(double width) => OnUi(async () =>
    {
        var (window, _) = await OnLinear(Many(assigned: 4, moved: 0), width);
        Settle(window);

        var card = Named<Border>(window, "LinearStrip");
        var rows = Rows(window);
        Assert.Equal(4, rows.Count);
        foreach (var name in new[] { "LinearSinceRowKey", "LinearSinceRowTitle", "LinearSinceRowTime" })
        {
            _ = Assert.Single(rows.Select(r => Math.Round(In(Part(r, name)!, card).X, 1, MidpointRounding.AwayFromZero)).Distinct());
        }

        _ = Assert.Single(rows.Select(r => Math.Round(Part(r, "LinearSinceRowTitle")!.Bounds.Width, 1, MidpointRounding.AwayFromZero)).Distinct());
        var titles = rows.Select(r => (TextBlock)Part(r, "LinearSinceRowTitle")!).ToList();
        Assert.Contains(titles, t => t.Text!.StartsWith("Fix typo", StringComparison.Ordinal));
        Assert.Contains(titles, t => t.Text!.StartsWith(LongTitle, StringComparison.Ordinal));
        Assert.All(titles, t => Assert.Equal(TextTrimming.CharacterEllipsis, t.TextTrimming));
        AssertNothingOverlapsOrLeavesItsRow(window);
    });

    [Theory]
    [InlineData(1728)]
    [InlineData(1000)]
    public Task A_group_with_no_transition_gives_the_column_back_and_the_time_follows_the_title(double width) => OnUi(async () =>
    {
        var (window, _) = await OnLinear(Many(assigned: 3, moved: 0, transitions: false), width);
        Settle(window);

        var rows = Rows(window);
        Assert.Equal(3, rows.Count);
        foreach (var row in rows)
        {
            Assert.Null(Part(row, "LinearSinceRowState"));
            var (title, time) = (In(Part(row, "LinearSinceRowTitle")!, row), In(Part(row, "LinearSinceRowTime")!, row));
            Assert.True(time.X - title.Right <= 16, string.Create(System.Globalization.CultureInfo.InvariantCulture, $"the time starts {time.X - title.Right} px after the title column"));
        }

        AssertNothingOverlapsOrLeavesItsRow(window);
    });

    [Theory]
    [InlineData(1000)]
    [InlineData(900)]
    public Task At_a_small_width_nothing_of_a_row_with_every_chip_is_clipped_or_overlaps(double width) => OnUi(async () =>
    {
        var (window, _) = await OnLinear(TwoMovedIssuesTheListKnows(), width);
        Settle(window);

        AssertNothingOverlapsOrLeavesItsRow(window);
        Frame(window, string.Create(System.Globalization.CultureInfo.InvariantCulture, $"linear-since-compact-{width}"), "l5228-");
    });

    [Fact]
    public Task In_a_card_too_narrow_for_one_line_a_row_wraps_on_purpose_with_its_facts_under_the_title() => OnUi(async () =>
    {
        var (window, _) = await OnLinear(TwoMovedIssuesTheListKnows(), width: 1000);
        Named<Border>(window, "LinearStrip").MaxWidth = 700;   // a card this narrow has no room for a 200 px title beside the facts
        Settle(window);

        var rows = Rows(window);
        Assert.Equal(2, rows.Count);
        foreach (var row in rows)
        {
            Assert.True(row.GetVisualDescendants().OfType<Ui.Views.Linear.SinceRowPanel>().Single().IsWrapped, "the facts are under the title");
            var (key, title, state, time) = (In(Part(row, "LinearSinceRowKey")!, row), In(Part(row, "LinearSinceRowTitle")!, row), In(Part(row, "LinearSinceRowState")!, row), In(Part(row, "LinearSinceRowTime")!, row));
            Assert.True(Math.Abs(key.Center.Y - title.Center.Y) <= 2, "the key shares the title's line");
            Assert.True(state.Y >= title.Bottom - 0.5 && time.Y >= title.Bottom - 0.5, "the facts are below the title");
            Assert.True(Math.Abs(state.X - title.X) <= 1, "the facts start where the title starts");
        }

        AssertNothingOverlapsOrLeavesItsRow(window);
        Frame(window, "linear-since-compact-wrapped", "l5228-");
    });

    private static Avalonia.Controls.Presenters.ScrollContentPresenter Viewport(Window window) =>
        Named<ScrollViewer>(window, "Pages").GetVisualDescendants().OfType<Avalonia.Controls.Presenters.ScrollContentPresenter>().First();

    private async Task<(Ui.Views.Shell.ShellWindow Window, ScrollViewer Pages, Border Header)> ExpandedAt320Of361(double width)
    {
        var (window, _) = await OnLinear(Many(assigned: 320, moved: 41), width);
        Named<Button>(window, "LinearSinceGroupToggle").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Settle(window);
        Assert.Equal(320 + 5, Rows(window).Count);
        return (window, Named<ScrollViewer>(window, "Pages"), Named<Border>(window, "LinearSinceGroupHeader"));
    }

    [Theory]
    [InlineData(1728)]
    [InlineData(1000)]
    public Task With_320_rows_expanded_the_group_header_stays_at_the_top_and_says_what_Mark_all_seen_covers(double width) => OnUi(async () =>
    {
        var (window, pages, header) = await ExpandedAt320Of361(width);
        var covers = header.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "LinearSinceGroupCovers");
        Assert.False(header.Classes.Contains("pinned"));
        Assert.False(covers.IsEffectivelyVisible);

        pages.Offset = new Vector(0, 4000);
        Settle(window);

        var texts = header.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text ?? string.Empty).ToList();
        Assert.True(Math.Abs(header.TranslatePoint(default, Viewport(window))!.Value.Y) <= 1, "the header is at the top of the viewport");
        Assert.True(header.Classes.Contains("pinned"));
        Assert.Equal(["Assigned to you", "320", "of 361", "Mark all seen covers all 361"], texts.Take(4), StringComparer.Ordinal);
        Assert.Equal("320 of 361 items", AutomationProperties.GetName(header.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "LinearSinceGroupCount").GetVisualParent()!));
        Assert.True(Visible(header, "LinearSinceGroupToggle"), "Show fewer stays in reach");
        Frame(window, string.Create(System.Globalization.CultureInfo.InvariantCulture, $"linear-since-320-pinned-{width}"), "l5228-");

        pages.Offset = new Vector(0, 0);
        Settle(window);

        Assert.False(header.Classes.Contains("pinned"));
        Assert.False(covers.IsEffectivelyVisible);
    });

    [Fact]
    public Task The_pinned_header_leaves_with_the_last_row_of_its_group() => OnUi(async () =>
    {
        var (window, pages, header) = await ExpandedAt320Of361(width: 1280);
        var next = window.GetVisualDescendants().OfType<Border>().Where(b => b.Name == "LinearSinceGroupHeader").ElementAt(1);
        next.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "LinearSinceGroupToggle").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));   // 41 rows under it: room to scroll it to the top
        Settle(window);

        pages.Offset = new Vector(0, pages.Offset.Y + next.TranslatePoint(default, Viewport(window))!.Value.Y - 10);   // the next group's header is 10 px under the viewport's top
        Settle(window);

        var (first, second) = (In(header, Viewport(window)), In(next, Viewport(window)));
        Assert.True(first.Bottom <= second.Y + 1, "the first header ends where the next group starts");
        Assert.True(first.Y < 0, "the first header is pushed out of the viewport");
    });

    [Fact]
    public Task A_row_focused_with_the_keyboard_shows_its_focus_ring_inside_its_row() => OnUi(async () =>
    {
        var (window, _) = await OnLinear(Many(assigned: 4, moved: 2), width: 1280);
        var row = Rows(window)[1];
        var open = row.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "LinearSinceRowOpen");
        var presenter = open.GetVisualDescendants().OfType<Avalonia.Controls.Presenters.ContentPresenter>().First(p => p.Name == "PART_ContentPresenter");
        var expected = ((ISolidColorBrush)open.FindResource("Brush.PrimaryHover")!).Color;

        Assert.True(open.Focus(Avalonia.Input.NavigationMethod.Tab));
        await Until(window, () => (presenter.BorderBrush as ISolidColorBrush)?.Color == expected, "the focus ring never drew");

        var ring = In(presenter, row);
        Assert.Equal(2.0, presenter.BorderThickness.Top);
        // The title button's -2 margin (QueueStyles, N9) lets the ring's own 2 px sit on the row's edge.
        Assert.True(ring.X >= -2 && ring.Y >= -2 && ring.Right <= row.Bounds.Width + 2 && ring.Bottom <= row.Bounds.Height + 2, "the ring is inside the row: " + ring);
        Assert.True(ring.Width > row.Bounds.Width / 2, "the ring runs the row's width");
        Assert.Contains("ENG-1002", AutomationProperties.GetName(open), StringComparison.Ordinal);
        Assert.Contains(LongTitle, AutomationProperties.GetName(open), StringComparison.Ordinal);
    });

    [Fact]
    public Task A_row_focused_under_the_pinned_header_is_scrolled_out_from_under_it() => OnUi(async () =>
    {
        var (window, pages, header) = await ExpandedAt320Of361(width: 1280);
        var row = Rows(window)[100];
        pages.Offset = new Vector(0, pages.Offset.Y + row.TranslatePoint(default, Viewport(window))!.Value.Y - 4);   // the row's top is 4 px under the viewport's top: the header covers it
        Settle(window);
        Assert.True(header.Classes.Contains("pinned"));
        Assert.True(In(row, Viewport(window)).Y < In(header, Viewport(window)).Bottom, "the header covers the row");

        Assert.True(row.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "LinearSinceRowOpen").Focus(Avalonia.Input.NavigationMethod.Tab));
        await Until(window, () => In(row, Viewport(window)).Y >= In(header, Viewport(window)).Bottom - 2, "the focused row stayed under the header");

        Assert.True(header.Classes.Contains("pinned"));
    });

    [Fact]
    public Task Show_fewer_on_the_pinned_header_goes_back_to_the_top_of_the_group() => OnUi(async () =>
    {
        var (window, pages, header) = await ExpandedAt320Of361(width: 1280);
        pages.Offset = new Vector(0, 4000);
        Settle(window);
        Assert.True(header.Classes.Contains("pinned"));

        header.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "LinearSinceGroupToggle").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Settle(window);

        Assert.False(header.Classes.Contains("pinned"));
        Assert.True(header.IsEffectivelyVisible && In(header, Viewport(window)).Y >= -0.5, "the header is in view at rest");
        Assert.Equal(5 + 5, Rows(window).Count);
    });

    private static string SixAssignedAndOneMention()
    {
        var items = new JsonArray();
        for (var i = 1; i <= 6; i++)
        {
            var n = i.ToString(System.Globalization.CultureInfo.InvariantCulture);
            items.Add(new JsonObject { ["kind"] = "assigned", ["key"] = "ENG-" + n, ["title"] = "Issue " + n, ["actor"] = null, ["at"] = "2025-12-31T23:00:00Z", ["from"] = null, ["to"] = null });
        }

        items.Add(new JsonObject { ["kind"] = "mentioned", ["key"] = "OPS-40", ["title"] = "Rotate the key", ["actor"] = null, ["at"] = "2025-12-31T22:00:00Z", ["from"] = null, ["to"] = null });
        return new JsonObject { ["marker"] = "lin_08de48c5e9b68800", ["count"] = 7, ["items"] = items }.ToJsonString();
    }

    [Theory]
    [InlineData(1000)]
    [InlineData(1280)]
    public Task Every_group_header_is_as_tall_with_the_Show_all_button_as_without(double width) => OnUi(async () =>
    {
        var (window, _) = await OnLinear(SixAssignedAndOneMention(), width);

        Assert.True(Visible(window, "LinearSinceGroupToggle"), "a group has the Show all button");
        var heights = window.GetVisualDescendants().OfType<Border>().Where(b => b.Name == "LinearSinceGroupHeader" && b.IsEffectivelyVisible).Select(b => b.Bounds.Height).ToList();
        Assert.True(heights.Count >= 2, "a group with the button and one without");
        _ = Assert.Single(heights.Distinct());
    });

    [Fact]
    public Task A_re_read_keeps_keyboard_focus_on_a_Show_fewer_button() => OnUi(async () =>
    {
        var (window, shell) = await OnLinear(SixAssignedAndOneMention());
        var toggle = Named<Button>(window, "LinearSinceGroupToggle");
        toggle.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Settle(window);
        Assert.Equal("Show fewer", toggle.Content);
        Assert.True(toggle.Focus());
        Settle(window);

        var again = JsonNode.Parse(SixAssignedAndOneMention())!.AsObject();   // why: the helper's own JSON object
        again["items"]!.AsArray()[6]!["at"] = "2025-12-31T22:30:00Z";   // the mention changed: a read with one changed row
        Server.LinearSinceAnswer = new RouteAnswer(System.Net.HttpStatusCode.OK, again.ToJsonString());
        await shell.Linear.Refresh(new Uri("http://127.0.0.1:7410/"), TestContext.Current.CancellationToken);
        Settle(window);

        Assert.Same(toggle, Named<Button>(window, "LinearSinceGroupToggle"));
        Assert.True(toggle.IsFocused);
    });

    [Fact]
    public Task Nothing_new_shows_the_empty_message_in_the_card_and_no_action() => OnUi(async () =>
    {
        var (window, _) = await OnLinear(GoldenFiles.Api("linear-since", "empty"));

        Assert.True(Visible(window, "LinearSinceNothing"));
        Assert.False(Visible(window, "LinearStripMarkAllSeen"));
        Frame(window, "linear-since-empty-900", "l2536-");
    });

    [Fact]
    public Task A_refused_key_shows_the_reason_and_one_Reconnect_button() => OnUi(async () =>
    {
        var mine = JsonNode.Parse(GoldenFiles.Api("linear-issues", "mine"))!.AsObject();   // why: the golden is a JSON object
        mine["feed"] = new JsonObject { ["state"] = "failing", ["lastSyncedAt"] = "2025-12-31T22:05:00.0000000Z", ["code"] = "SND-CONTEXT-071", ["reread"] = null };
        Server.LinearIssuesAnswer = new RouteAnswer(System.Net.HttpStatusCode.OK, mine.ToJsonString());
        var (window, _) = await OnLinear();

        Assert.True(Visible(window, "LinearStripReason"));
        Assert.Equal("Reconnect", Named<Button>(window, "LinearStripReconnect").Content);
        Assert.True(Visible(window, "LinearStripGroups"));   // the stored changes stay under the reason
        Frame(window, "linear-since-error-900", "l2536-");
    });

    [Fact]
    public Task Not_connected_is_one_card_as_wide_as_the_page_and_New_issue_is_disabled() => OnUi(async () =>
    {
        Server.LinearIssuesAnswer = RouteAnswer.Api("linear-issues", "not-connected");
        var (window, _) = await OnLinearConnect();

        var card = Named<Border>(window, "LinearConnect");
        var page = Named<StackPanel>(window, "LinearFilterBar").GetVisualAncestors().OfType<StackPanel>().First();
        Assert.True(card.Bounds.Width >= page.Bounds.Width - 1, "the card runs the page's width");
        Assert.False(Named<Button>(window, "CreateButton").IsEnabled);
        Frame(window, "linear-not-connected-900", "l2536-");
    });

    private async Task<(Ui.Views.Shell.ShellWindow Window, ViewModels.Shell.ShellViewModel Shell)> OnLinearConnect()
    {
        var (window, shell) = await Connected(width: 900, height: 700);
        shell.GoTo(PageId.Work);
        shell.Linear.Choose(linear: true);
        await Until(window, () => Visible(window, "LinearConnect"), "the connect card never showed");
        return (window, shell);
    }
}
