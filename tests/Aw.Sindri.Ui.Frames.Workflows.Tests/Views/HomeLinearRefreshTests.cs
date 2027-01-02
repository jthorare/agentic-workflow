using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Styling;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;

namespace Aw.Sindri.Ui.Frames.Workflows.Tests.Views;

/// <summary>Keep this quiet Home case when ranking the inbox (#3733). The assigned issues and stored activity are independent reads.</summary>
[Lane(TestLane.Integration)]
public sealed class HomeLinearRefreshTests : FrameHost
{
    [Theory]
    [InlineData(1728)]
    [InlineData(1000)]
    public Task Retry_restores_assignments_without_losing_cached_changes_or_hiding_the_queue(int width) => OnUi(async () =>
    {
        QuietHome();
        Server.LinearIssuesAnswer = RouteAnswer.Problem(HttpStatusCode.InternalServerError, "SND-X-500", "Assignments unavailable");
        Server.LinearSinceAnswer = ChangedIssues();
        var (window, shell) = await Connected(s => !s.Todo.IsLoading && !s.Elsewhere.IsLoading && !s.NeedsYou.IsLoading
            && s.Linear.NewCount == 361 && s.Setup.IsHomeLineShown, width, 900);
        window.RequestedThemeVariant = ThemeVariant.Dark;
        var name = string.Create(CultureInfo.InvariantCulture, $"home-5225-{width}");
        Frame(window, name + "-failed", prefix: "");

        var retry = Named<Button>(window, "ElsewhereLinearRetry");
        var assignments = Named<Button>(window, "ElsewhereLinear");
        var activity = Named<Button>(window, "LinearNewLink");
        Assert.Contains("assigned", Words(assignments), StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Linear", Words(assignments), StringComparison.Ordinal);
        Assert.Equal("Retry", Words(retry));
        Assert.Contains("361", Words(activity), StringComparison.Ordinal);
        Assert.Contains("issues", Words(activity), StringComparison.OrdinalIgnoreCase);
        Assert.Contains("cached", Words(activity), StringComparison.OrdinalIgnoreCase);
        Assert.Contains("chang", Words(activity), StringComparison.OrdinalIgnoreCase);
        var error = OnScreen(window, assignments);
        var action = OnScreen(window, retry);
        var changes = OnScreen(window, activity);
        Assert.InRange(action.Left - error.Right, 0, 24);
        Assert.InRange(Math.Abs(error.Center.Y - action.Center.Y), 0, 4);
        Assert.InRange(Math.Abs(changes.Center.Y - action.Center.Y), 0, 64);
        Assert.False(changes.Intersects(action) || changes.Intersects(error));
        CheckQuietHome(window);

        Server.LinearIssuesAnswer = RouteAnswer.Api("linear-issues", "mine");
        retry.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, retry));
        await Until(window, () => !shell.Elsewhere.IsLoading && !Visible(window, "ElsewhereLinearRetry"));
        Frame(window, name + "-restored", prefix: "");
        Assert.Equal("3 Linear issues assigned", Words(Named<Button>(window, "ElsewhereLinear")));
        var restored = Named<Button>(window, "LinearNewLink");
        Assert.Equal(361, shell.Linear.NewCount);
        Assert.Contains("361", Words(restored), StringComparison.Ordinal);
        _ = OnScreen(window, restored);
        CheckQuietHome(window);
    });

    private static string Words(Button button) => Assert.IsType<TextBlock>(button.Content).Text ?? string.Empty;

    private static Rect OnScreen(Window window, Control control)
    {
        Assert.True(control.IsEffectivelyVisible && control.Bounds.Width > 0 && control.Bounds.Height > 0, control.Name);
        var bounds = new Rect(Assert.NotNull(control.TranslatePoint(default, window)), control.Bounds.Size);
        Assert.True(new Rect(window.ClientSize).Contains(bounds), control.Name);
        return bounds;
    }

    private static void CheckQuietHome(Window window)
    {
        _ = OnScreen(window, Named<Button>(window, "SetupHomeContinue"));
        Assert.InRange(OnScreen(window, Named<Border>(window, "NeedsYouPanel")).Height, 1, 80);
        Assert.InRange(OnScreen(window, Named<Border>(window, "RunningPanel")).Height, 1, 80);
        var queued = Named<ItemsControl>(window, "QueuedRows");
        Assert.Equal(1, queued.ItemCount);
        _ = OnScreen(window, queued);
    }

    private void QuietHome()
    {
        var setup = GoldenFiles.Node("setup", "map-building");
        setup["steps"]![7] = GoldenFiles.Node("setup", "first-run")["steps"]![7]!.DeepClone();
        Server.SetupAnswer = new RouteAnswer(HttpStatusCode.OK, setup.ToJsonString());
        var queue = JsonNode.Parse(GoldenFiles.UiScenarios("queue", "fixture"))!;
        var group = queue["groups"]![3]!;
        group["items"] = new JsonArray(group["items"]![0]!.DeepClone());
        Server.QueueView = new RouteAnswer(HttpStatusCode.OK, queue.ToJsonString());
        var todos = JsonNode.Parse(TodoSample.List)!;
        todos["todos"] = new JsonArray();
        Server.TodosAnswer = new RouteAnswer(HttpStatusCode.OK, todos.ToJsonString());
        Server.NeedsYouView = RouteAnswer.UiScenarios("needs-you", "extra-nothing");
    }

    private static RouteAnswer ChangedIssues()
    {
        // The three original changes span two issues. Add 359 more so counting events would give 362.
        var since = GoldenFiles.Node("linear-since", "three");
        var items = since["items"]!.AsArray();
        for (var i = 1; i <= 359; i++)
        {
            var change = items[0]!.DeepClone();
            change["key"] = string.Create(CultureInfo.InvariantCulture, $"DEMO-{i}");
            items.Add(change);
        }

        since["count"] = items.Count;
        return new RouteAnswer(HttpStatusCode.OK, since.ToJsonString());
    }
}
