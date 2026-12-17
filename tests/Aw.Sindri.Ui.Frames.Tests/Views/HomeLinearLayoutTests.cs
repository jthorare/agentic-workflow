using System.Net;
using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Styling;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels.Shell;

namespace Aw.Sindri.Ui.Frames.Tests.Views;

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
            && s.Linear.NewCount == 2 && s.Setup.IsHomeLineShown, width, 900);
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

    private static void CheckActivity(Window window, string name)
    {
        var button = Named<Button>(window, name);
        Assert.True(button.IsEffectivelyVisible);
        Assert.Equal("2 Linear issues changed since you looked (cached)", Assert.IsType<TextBlock>(button.Content).Text);
    }

    private static void CheckActions(Window window, params Rect[] controls)
    {
        var setup = UpperHalf(window, "SetupHomeContinue");
        var queued = UpperHalf(window, "QueuedRows");
        Assert.Equal(1, Named<ItemsControl>(window, "QueuedRows").ItemCount);
        Assert.InRange(UpperHalf(window, "NeedsYouPanel").Height, 1, 70);
        Assert.InRange(UpperHalf(window, "RunningPanel").Height, 1, 70);
        Assert.InRange(UpperHalf(window, "TodoPanelFrame").Height, 1, 104);
        Assert.All(controls, control =>
        {
            Assert.True(setup.Bottom <= control.Top);
            Assert.True(control.Bottom <= queued.Top);
        });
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
        Server.SetupAnswer = RouteAnswer.Api("setup", "map-building");
        Server.LinearIssuesAnswer = RouteAnswer.Problem(HttpStatusCode.InternalServerError, "SND-X-500", "Assignments unavailable");
        Server.NeedsYouView = RouteAnswer.SpecShaped("needs-you", "extra-nothing");
        var queue = JsonNode.Parse(GoldenFiles.SpecShaped("queue", "fixture"))!;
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
