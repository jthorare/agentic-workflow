using System.Net;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;

namespace Aw.Sindri.Ui.Tests.Queue;

/// <summary>The Queue's problem and stale retry buttons in headless windows (#3064).</summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class QueueStateViewTests : FrameHost
{
    private static void Click(Window window, string name) => Named<Button>(window, name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    [Fact]
    public Task Queue_problem_and_stale_states_show_plain_text_and_Try_again_buttons() => OnUi(async () =>
    {
        Server.QueueView = RouteAnswer.Problem(HttpStatusCode.ServiceUnavailable, "SND-API-011", "The views didn't catch up within 2 s");
        var (window, shell) = await Connected(ready: s => !s.Queue.IsLoading, width: 1200, height: 900);
        shell.GoTo(PageId.Work);
        Settle(window);

        Assert.True(Visible(window, "QueueProblem"));
        Assert.True(Visible(window, "QueueProblemRetry"));
        Assert.DoesNotContain("SND-API-011", Named<TextBlock>(window, "QueueProblemText").Text, StringComparison.Ordinal);

        Server.QueueView = RouteAnswer.UiScenarios("queue", "fixture");
        Click(window, "QueueProblemRetry");
        await Until(window, () => !shell.Queue.HasProblem && shell.Queue.Total > 0);

        Server.QueueView = RouteAnswer.Problem(HttpStatusCode.ServiceUnavailable, "SND-API-011", "behind");
        await shell.Queue.Refresh(shell.Health.ApiUrl()!, Token);
        Settle(window);
        Assert.True(Visible(window, "QueueStale"));
        Assert.True(Visible(window, "QueueStaleRetry"));

        Server.QueueView = RouteAnswer.UiScenarios("queue", "fixture");
        Click(window, "QueueStaleRetry");
        await Until(window, () => !shell.Queue.IsStale);
    });
}
