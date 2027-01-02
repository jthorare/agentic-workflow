using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Styling;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels.Shell;
using Aw.Sindri.Ui.Views.Controls.Rows;

namespace Aw.Sindri.Ui.Frames.Workflows.Tests.Views;

/// <summary>Keep the cached activity label when Decisions hides Todo, and the actions in reach on a quiet Home.</summary>
[Lane(TestLane.Integration)]
public sealed class HomeLinearLayoutTests : FrameHost
{
    [Theory]
    [InlineData(1728)]
    [InlineData(1000)]
    public Task Activity_shares_the_Retry_row_and_stays_labeled_in_Decisions(int width) => OnUi(async () =>
    {
        ServeQuietHome();
        var (window, shell) = await Connected(s => !s.Todo.IsLoading && !s.Elsewhere.IsLoading && !s.NeedsYou.IsLoading
            && s.Linear.NewCount == 361 && s.Setup.IsHomeLineShown, width, 900);
        window.RequestedThemeVariant = ThemeVariant.Dark;
        Settle(window);

        var retry = UpperHalf(window, "ElsewhereLinearRetry");
        var error = UpperHalf(window, "ElsewhereLinear");
        var activity = UpperHalf(window, "LinearNewLink");
        Assert.InRange(Math.Abs(activity.Center.Y - retry.Center.Y), 0, 2);
        Assert.InRange(Math.Abs(error.Center.Y - retry.Center.Y), 0, 2);
        Assert.InRange(retry.Left - error.Right, 0, 16);
        Assert.InRange(activity.Left - retry.Right, 0, 32);
        CheckActivity(window, "LinearNewLink");
        Assert.False(Visible(window, "ReviewsWaitingLink"));
        _ = UpperHalf(window, "ElsewhereReviews");
        CheckActions(window, error, retry, activity);

        shell.GoTo(PageId.Home, HomeFilter.Decisions);
        Settle(window);
        Assert.False(Visible(window, "TodoPanelHost"));
        Assert.False(Visible(window, "LinearNewLink"));
        Assert.True(Visible(window, "ReviewsWaitingLink"));
        CheckActivity(window, "DecisionsLinearNewLink");
        Assert.False(UpperHalf(window, "DecisionsLinearNewLink").Intersects(UpperHalf(window, "ReviewsWaitingLink")));
    });

    // Ranked inbox (#3733) reads its own rows while the panel's assigned-issues read is unavailable.
    [Theory]
    [InlineData(1728)]
    [InlineData(1000)]
    public Task Ranked_inbox_draws_its_rows_during_an_assignment_failure_and_panels_can_retry(int width) => OnUi(async () =>
    {
        ServeQuietHome();
        var (window, shell) = await Connected(s => !s.Todo.IsLoading && !s.Elsewhere.IsLoading && !s.NeedsYou.IsLoading
            && s.Linear.NewCount == 361 && s.Setup.IsHomeLineShown, width, 900);
        window.RequestedThemeVariant = ThemeVariant.Dark;
        Settle(window);
        Assert.True(Visible(window, "ElsewhereLinearRetry"));
        CheckActivity(window, "LinearNewLink");

        await shell.ShowHomeAsRows(rows: true);
        await Until(window, () => Visible(window, "HomeRowList") && Named<RowList>(window, "HomeRowList").RealizedRowCount == 6);
        Assert.Equal(6, Assert.Single(shell.HomeRows.Groups).Rows.Count);
        Assert.False(Visible(window, "ElsewhereLinearRetry"));
        Assert.False(Visible(window, "LinearNewLink"));
        Assert.Equal(361, shell.Linear.NewCount);

        await shell.ShowHomeAsRows(rows: false);
        await Until(window, () => Visible(window, "ElsewhereLinearRetry"));
        Assert.False(Visible(window, "HomeRowList"));
        CheckActivity(window, "LinearNewLink");
        Server.LinearIssuesAnswer = RouteAnswer.Api("linear-issues", "mine");
        var retry = Named<Button>(window, "ElsewhereLinearRetry");
        retry.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, retry));
        await Until(window, () => !Visible(window, "ElsewhereLinearRetry"));
        var assigned = Named<Button>(window, "ElsewhereLinear");
        Assert.Equal("3 Linear issues assigned", Assert.IsType<TextBlock>(assigned.Content).Text);
        CheckActivity(window, "LinearNewLink");
    });

    private static void CheckActivity(Window window, string name)
    {
        var button = Named<Button>(window, name);
        Assert.True(button.IsEffectivelyVisible);
        Assert.Equal("361 Linear issues changed since you looked (cached)", Assert.IsType<TextBlock>(button.Content).Text);
    }

    private static void CheckActions(Window window, params Rect[] controls)
    {
        var setup = UpperHalf(window, "SetupHomeContinue");
        var queued = UpperHalf(window, "QueuedRows");
        Assert.Equal(1, Named<ItemsControl>(window, "QueuedRows").ItemCount);
        CheckCompactGroup(window, "NeedsYou");
        CheckCompactGroup(window, "Running");
        Assert.InRange(UpperHalf(window, "QueuedPanel").Top, 1, 360);
        Assert.InRange(queued.Bottom, 1, 425);
        Assert.InRange(UpperHalf(window, "TodoPanelFrame").Height, 1, 104);
        Assert.All(controls, control =>
        {
            Assert.True(setup.Bottom <= control.Top);
            Assert.True(control.Bottom <= queued.Top);
        });
    }

    private static void CheckCompactGroup(Window window, string group)
    {
        var heading = UpperHalf(window, group + "Heading");
        var status = UpperHalf(window, group + "Empty");
        Assert.InRange(UpperHalf(window, group + "Panel").Height, 1, 44);
        Assert.InRange(Math.Abs(heading.Center.Y - status.Center.Y), 0, 2);
        Assert.True(heading.Right < status.Left);
    }

    private static Rect UpperHalf(Window window, string name)
    {
        var control = Named<Control>(window, name);
        Assert.True(control.IsEffectivelyVisible && control.Bounds.Width > 0 && control.Bounds.Height > 0, name);
        var bounds = new Rect(Assert.NotNull(control.TranslatePoint(default, window)), control.Bounds.Size);
        Assert.True(new Rect(0, 0, window.ClientSize.Width, window.ClientSize.Height / 2).Contains(bounds), name);
        return bounds;
    }

    private void ServeQuietHome()
    {
        var setup = GoldenFiles.Node("setup", "map-building");
        setup["steps"]![7] = GoldenFiles.Node("setup", "first-run")["steps"]![7]!.DeepClone();
        Server.SetupAnswer = new RouteAnswer(HttpStatusCode.OK, setup.ToJsonString());
        var since = GoldenFiles.Node("linear-since", "three");
        var changes = since["items"]!.AsArray();
        while (changes.Count < 362)
        {
            var change = changes[0]!.DeepClone();
            change["key"] = string.Create(CultureInfo.InvariantCulture, $"TEST-{changes.Count}");
            changes.Add(change);
        }

        since["count"] = changes.Count;
        Server.LinearSinceAnswer = new RouteAnswer(HttpStatusCode.OK, since.ToJsonString());
        Server.LinearIssuesAnswer = RouteAnswer.Problem(HttpStatusCode.InternalServerError, "SND-X-500", "Assignments unavailable");
        Server.NeedsYouView = RouteAnswer.UiScenarios("needs-you", "extra-nothing");
        var queue = JsonNode.Parse(GoldenFiles.UiScenarios("queue", "fixture"))!;
        var items = queue["groups"]![3]!["items"]!.AsArray();
        while (items.Count > 1)
        {
            items.RemoveAt(1);
        }

        Server.QueueView = new RouteAnswer(HttpStatusCode.OK, queue.ToJsonString());
        var todos = JsonNode.Parse(TodoSample.List)!;
        todos["todos"] = new JsonArray();
        Server.TodosAnswer = new RouteAnswer(HttpStatusCode.OK, todos.ToJsonString());
    }
}
