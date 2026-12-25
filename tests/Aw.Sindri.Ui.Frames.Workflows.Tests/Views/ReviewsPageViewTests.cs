using System.Net;
using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels.Reviews;
using Aw.Sindri.Ui.ViewModels.Shell;
using Aw.Sindri.Ui.Views.Shell;

namespace Aw.Sindri.Ui.Frames.Workflows.Tests.Views;

/// <summary>The Reviews page in the window (mockups list-main, list-state-nologin, list-state-empty): the two group headings, the login prompt and the empty lines.</summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class ReviewsPageViewTests : FrameHost
{
    private async Task<(ShellWindow Window, ShellViewModel Shell)> OnReviews(string? scenario = null)
    {
        if (scenario is not null)
        {
            Server.ReviewsAnswer = RouteAnswer.Api("reviews", scenario);
        }

        var (window, shell) = await Connected();
        shell.GoTo(PageId.Reviews);
        await Until(window, () => !shell.Reviews.IsLoading, "the Reviews page never read the list");
        return (window, shell);
    }

    [Fact]
    public Task The_sidebar_draws_both_entries_and_the_queue_a_heading_per_repo() => OnUi(async () =>
    {
        var (window, shell) = await OnReviews();

        var entries = window.GetVisualDescendants().OfType<Button>().Where(b => b.Name == "ReviewsBoardEntry" && b.IsEffectivelyVisible).Select(b => AutomationProperties.GetName(b));
        Assert.Equal(["Needs My Review, 2 PRs, shown", "My PRs, 2 PRs"], entries, StringComparer.Ordinal);
        var headings = window.GetVisualDescendants().OfType<Button>().Where(b => b.Name == "ReviewsRepoFold" && b.IsEffectivelyVisible).Select(b => AutomationProperties.GetName(b));
        Assert.Equal(["acme/api, 1 PR, open", "acme/web, 1 PR, open"], headings, StringComparer.Ordinal);
        Assert.Equal(2, window.GetVisualDescendants().OfType<Border>().Count(b => b.Name == "ReviewRowFrame" && b.IsEffectivelyVisible));   // only the picked entry's rows are drawn
        Assert.Equal(ReviewBoard.NeedsMyReview, shell.Reviews.SelectedBoard);
    });

    [Fact]
    public Task No_login_draws_the_prompt_and_no_groups() => OnUi(async () =>
    {
        var (window, _) = await OnReviews("no-login");

        Assert.True(Visible(window, "ReviewsLogin"));
        Assert.Equal("joi-example", Named<TextBox>(window, "ReviewsLoginField").Text);
        Assert.True(Named<Button>(window, "ReviewsLoginSave").IsEnabled);   // the suggestion fills the field, so Save can be pressed
        Assert.False(Visible(window, "ReviewsQueueArea"));
    });

    [Fact]
    public Task No_rows_draws_the_empty_lines() => OnUi(async () =>
    {
        var (window, _) = await OnReviews("empty");

        Assert.True(Visible(window, "ReviewsEmpty"));
        Assert.False(Visible(window, "ReviewsLogin"));
    });

    [Fact]
    public Task No_repo_read_draws_the_reason_and_a_button_that_reads_the_repo() => OnUi(async () =>
    {
        var list = JsonNode.Parse(GoldenFiles.Api("reviews", "empty"))!;   // why: the golden is a JSON document
        list["freshness"] = new JsonArray();
        list["unread"] = new JsonArray("acme/app");
        Server.ReviewsAnswer = new RouteAnswer(HttpStatusCode.OK, list.ToJsonString());
        var (window, _) = await OnReviews();

        Assert.True(Visible(window, "ReviewsEmpty"));
        var button = window.GetVisualDescendants().OfType<Button>().Single(static b => b.IsEffectivelyVisible && AutomationProperties.GetName(b) == "Read pull requests of acme/app");
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

        Assert.Equal(["acme/app"], Server.ReadPullsRepos, StringComparer.Ordinal);
    });

    [Fact]
    public Task At_900_px_a_refused_repo_is_said_in_full_inside_the_empty_page() => OnUi(async () =>
    {
        const string Fix = "Context is written in flow style or holds a single value, not a block map (fix: write context.sources.github as a block, or add the repo to it by hand)";
        var list = JsonNode.Parse(GoldenFiles.Api("reviews", "empty"))!;   // why: the golden is a JSON document
        list["freshness"] = new JsonArray();
        list["unread"] = new JsonArray("acme/app");
        Server.ReviewsAnswer = new RouteAnswer(HttpStatusCode.OK, list.ToJsonString());
        Server.ReadPullsAnswer = RouteAnswer.Problem(HttpStatusCode.BadRequest, "SND-PROFILE-001", Fix);
        var (window, _) = await OnReviews();
        window.Width = 900;

        window.GetVisualDescendants().OfType<Button>().Single(static b => b.IsEffectivelyVisible && AutomationProperties.GetName(b) == "Read pull requests of acme/app")
            .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        TextBlock? Said() => window.GetVisualDescendants().OfType<TextBlock>().SingleOrDefault(static t => t.IsEffectivelyVisible && t.Text?.Contains("by hand)", StringComparison.Ordinal) == true);
        await Until(window, () => Said() is not null, "the refusal never showed");

        var line = Said()!;
        var panel = Named<Border>(window, "ReviewsEmpty");
        Assert.InRange(line.TextLayout.WidthIncludingTrailingWhitespace, 1, line.Bounds.Width + 0.5);
        Assert.InRange(line.TextLayout.Height, 1, line.Bounds.Height + 0.5);
        Assert.InRange(line.TranslatePoint(new Point(line.Bounds.Width, 0), panel)!.Value.X, 0, panel.Bounds.Width);
    });

    [Fact]
    public Task The_header_button_opens_the_library_sheet_with_its_sections() => OnUi(async () =>
    {
        Server.LibraryAnswer = RouteAnswer.Api("library", "with-errors");
        var (window, shell) = await OnReviews();
        Assert.False(Visible(window, "ReviewsLibrarySummary"));

        Named<Button>(window, "ReviewsLibrary").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Until(window, () => shell.IsLibrarySheet && shell.IsSheetOpen && !shell.Reviews.Library.IsLoading && Visible(window, "ReviewsLibrarySummary"), "the library sheet never showed");

        var titles = window.GetVisualDescendants().OfType<TextBlock>().Where(t => t.Name == "ReviewsLibrarySectionTitle" && t.IsEffectivelyVisible).Select(t => t.Text);
        Assert.Equal(["Docs with errors"], titles, StringComparer.Ordinal);
        Assert.Equal("41 docs, 3 with errors", Named<TextBlock>(window, "ReviewsLibrarySummary").Text);

        shell.CloseSheet();
        await Until(window, () => !Visible(window, "ReviewsLibrarySummary") && !shell.Reviews.Library.IsOpen, "the library sheet never closed");
    });

    [Fact]
    public Task At_1000_px_the_library_sheet_covers_the_page_and_Close_returns_focus_to_the_header_button() => OnUi(async () =>
    {
        var (window, shell) = await Connected(width: 1000);
        shell.GoTo(PageId.Reviews);
        await Until(window, () => !shell.Reviews.IsLoading, "the Reviews page never read the list");
        var button = Named<Button>(window, "ReviewsLibrary");
        Assert.True(button.IsEffectivelyEnabled);   // RaiseEvent below skips IsEnabled: a pointer press would not

        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Until(window, () => shell.IsLibrarySheet && !shell.Reviews.Library.IsLoading && Visible(window, "ReviewsLibrarySummary"), "the library sheet never showed");

        var sheet = window.Get<Border>("Sheet");
        Assert.Contains("covers", sheet.Classes, StringComparer.Ordinal);
        Assert.False(window.Get<Border>("Page").IsEffectivelyEnabled);
        Assert.Equal(sheet.Bounds.Width, window.ClientSize.Width, precision: 0);   // it takes the whole window width
        Assert.True(sheet.IsVisualAncestorOf(Named<TextBlock>(window, "ReviewsLibrarySummary")));

        shell.CloseSheet();
        await Until(window, () => ReferenceEquals(TopLevel.GetTopLevel(window)?.FocusManager?.GetFocusedElement(), button), "focus never came back to the library button");
    });

    [Fact]
    public Task J_and_K_move_the_row_focus_and_a_refresh_leaves_it_on_the_same_PR() => OnUi(async () =>
    {
        var (window, shell) = await OnReviews();
        List<Border> Rows() => [.. window.GetVisualDescendants().OfType<Border>().Where(b => b.Name == "ReviewRowFrame" && b.IsEffectivelyVisible)];
        _ = Rows()[0].Focus(NavigationMethod.Tab);
        Rows()[0].RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.J, Source = Rows()[0] });
        var focused = Rows().Single(r => r.IsKeyboardFocusWithin);
        var pr = ((ReviewRowViewModel)focused.DataContext!).Ref;
        Assert.Equal(Rows()[1], focused);

        await shell.Reviews.Refresh(new Uri("http://127.0.0.1:7410/"), TestContext.Current.CancellationToken);
        await Task.Yield();

        var after = Rows().Single(r => r.IsKeyboardFocusWithin);
        Assert.Equal(pr, ((ReviewRowViewModel)after.DataContext!).Ref);
        Assert.Same(focused, after);
    });

    [Fact]
    public Task Clicking_a_PR_row_opens_on_left_release_and_not_on_down_drag_off_or_right_click() => OnUi(async () =>
    {
        var (window, shell) = await OnReviews();
        Settle(window);
        var row = window.GetVisualDescendants().OfType<Border>().First(b => b.Name == "ReviewRowFrame" && b.IsEffectivelyVisible);
        var model = (ReviewRowViewModel)row.DataContext!;
        var center = row.TranslatePoint(new Point(row.Bounds.Width / 2, row.Bounds.Height / 2), window)!.Value;

        window.MouseDown(center, MouseButton.Right);
        window.MouseUp(center, MouseButton.Right);
        Settle(window);
        Assert.False(shell.IsReviewPageShown);

        window.MouseDown(center, MouseButton.Left);
        Settle(window);
        Assert.False(shell.IsReviewPageShown);

        window.MouseMove(new Point(1, 1));
        window.MouseUp(new Point(1, 1), MouseButton.Left);
        Settle(window);
        Assert.False(shell.IsReviewPageShown);

        window.MouseDown(center, MouseButton.Left);
        window.MouseUp(center, MouseButton.Left);
        await Until(window, () => shell.IsReviewPageShown, "clicking the PR row never opened the review page");

        Assert.Equal(model.Ref, shell.ReviewPage.Ref);
    });

    [Fact]
    public Task Each_PR_row_exposes_an_invocable_button_that_opens_its_review_page() => OnUi(async () =>
    {
        var (window, shell) = await OnReviews();
        var button = window.GetVisualDescendants().OfType<Button>().First(b => b.Name == "ReviewRowOpen" && b.IsEffectivelyVisible);
        var model = (ReviewRowViewModel)button.DataContext!;
        Assert.False(button.Focusable);   // the row Border remains the single keyboard focus stop

        var peer = ControlAutomationPeer.CreatePeerForElement(button);
        var invoke = Assert.IsType<IInvokeProvider>(peer, exactMatch: false);
        invoke.Invoke();
        await Until(window, () => shell.IsReviewPageShown, "invoking the PR row button never opened the review page");

        Assert.Equal(model.Ref, shell.ReviewPage.Ref);
    });

    [Fact]
    public Task The_column_headings_read_the_labels() => OnUi(async () =>
    {
        var (window, _) = await OnReviews();

        var texts = window.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text).ToList();
        string[] heads = [ViewModels.Labels.ReviewsColPr, ViewModels.Labels.ReviewsColAuthor, ViewModels.Labels.ReviewsColAge, ViewModels.Labels.ReviewsColCi, ViewModels.Labels.ReviewsColReview, ViewModels.Labels.ReviewsColComments];
        Assert.Equal(heads, texts.Where(t => heads.Contains(t, StringComparer.Ordinal)).Take(6), StringComparer.Ordinal);
    });

    private static List<Border> Headings(Visual window) => [.. window.GetVisualDescendants().OfType<Border>().Where(b => b.Name == "ReviewsRepoHeading" && b.IsEffectivelyVisible)];

    private static int RowFrames(Visual window) => window.GetVisualDescendants().OfType<Border>().Count(b => b.Name == "ReviewRowFrame" && b.IsEffectivelyVisible);

    [Fact]
    public Task A_row_draws_its_labels_its_decision_and_its_comment_count() => OnUi(async () =>
    {
        var (window, _) = await OnReviews();

        var labels = window.GetVisualDescendants().OfType<ItemsControl>().Where(i => i.Name == "ReviewRowLabels" && i.IsEffectivelyVisible)
            .Select(i => string.Join(',', i.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text)));
        Assert.Equal("bug,api;design", string.Join(';', labels));
        var chips = window.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text).ToList();
        Assert.Contains("changes requested", chips, StringComparer.Ordinal);
        Assert.Contains("3", chips, StringComparer.Ordinal);   // the comment count
    });

    [Fact]
    public Task Pressing_a_heading_folds_its_PRs_and_pressing_My_PRs_shows_the_other_queue() => OnUi(async () =>
    {
        var (window, shell) = await OnReviews();
        var fold = window.GetVisualDescendants().OfType<Button>().First(b => b.Name == "ReviewsRepoFold" && b.IsEffectivelyVisible);

        Assert.IsType<IInvokeProvider>(ControlAutomationPeer.CreatePeerForElement(fold), exactMatch: false).Invoke();

        Assert.Equal((true, 1), (shell.Reviews.Repos[0].IsFolded, RowFrames(window)));
        var mine = window.GetVisualDescendants().OfType<Button>().First(b => b.Name == "ReviewsBoardEntry" && (AutomationProperties.GetName(b) ?? string.Empty).StartsWith("My PRs", StringComparison.Ordinal));
        Assert.IsType<IInvokeProvider>(ControlAutomationPeer.CreatePeerForElement(mine), exactMatch: false).Invoke();
        Settle(window);

        Assert.Equal((ReviewBoard.MyPrs, 2), (shell.Reviews.SelectedBoard, RowFrames(window)));
    });

    [Fact]
    public Task Dropping_one_heading_on_another_reorders_the_queue() => OnUi(async () =>
    {
        var (window, shell) = await OnReviews();
        Settle(window);
        var headings = Headings(window);
        var (api, web) = (headings[0], headings[1]);
        using var transfer = new DataTransfer();
        transfer.Add(DataTransferItem.CreateText("aw.sindri.reviews.repo:acme/api"));

        web.RaiseEvent(new DragEventArgs(DragDrop.DropEvent, transfer, web, default, KeyModifiers.None));
        Settle(window);

        Assert.Equal("acme/web acme/api", string.Join(' ', shell.Reviews.Repos.Select(r => r.Repo)));
        Assert.Equal(api.DataContext, shell.Reviews.Repos[1]);
    });

    [Fact]
    public Task A_drop_that_is_not_a_repo_heading_changes_nothing() => OnUi(async () =>
    {
        var (window, shell) = await OnReviews();
        var web = Headings(window)[1];
        using var transfer = new DataTransfer();
        transfer.Add(DataTransferItem.CreateText("aw.sindri.board.card:crd_1"));

        web.RaiseEvent(new DragEventArgs(DragDrop.DropEvent, transfer, web, default, KeyModifiers.None));

        Assert.Equal("acme/api acme/web", string.Join(' ', shell.Reviews.Repos.Select(r => r.Repo)));
    });

    [Fact]
    public Task A_heading_has_a_menu_with_the_order_and_hide_actions() => OnUi(async () =>
    {
        var (window, _) = await OnReviews();

        var menu = Assert.IsType<ContextMenu>(Headings(window)[0].ContextMenu);

        Assert.Equal("Move to Top|Move Up|Move Down|Reset Repo Order to A to Z|Hide Repo", string.Join('|', menu.Items.OfType<MenuItem>().Select(m => m.Header)));
    });

    [Fact]
    public Task Choosing_Move_to_Top_in_an_opened_heading_menu_reorders_the_queue() => OnUi(async () =>
    {
        var (window, shell) = await OnReviews();
        Settle(window);
        var web = Headings(window)[1];
        var menu = Assert.IsType<ContextMenu>(web.ContextMenu);
        menu.Open(web);
        Settle(window);

        var top = menu.Items.OfType<MenuItem>().First();
        top.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        Settle(window);

        Assert.Equal("acme/web acme/api", string.Join(' ', shell.Reviews.Repos.Select(r => r.Repo)));
    });

    [Fact]
    public Task A_refused_repo_reason_draws_once_above_the_queue() => OnUi(async () =>
    {
        var reason = "GitHub refused github:work for acme/web";
        var list = JsonNode.Parse(GoldenFiles.Api("reviews", "some"))!;
        list["groups"]![0]!["sections"]![1]!["rows"]![0]!["notReadReason"] = reason;
        list["groups"]![1]!["sections"]![1]!["rows"]![0]!["notReadReason"] = reason;
        Server.ReviewsAnswer = new RouteAnswer(HttpStatusCode.OK, list.ToJsonString());

        var (window, _) = await OnReviews();

        Assert.True(Visible(window, "ReviewsNotReadReasons"));
        var lines = Named<ItemsControl>(window, "ReviewsNotReadReasons").GetVisualDescendants().OfType<TextBlock>().Where(static t => t.IsEffectivelyVisible).Select(static t => t.Text);
        Assert.Equal([reason], lines, StringComparer.Ordinal);
    });
}
