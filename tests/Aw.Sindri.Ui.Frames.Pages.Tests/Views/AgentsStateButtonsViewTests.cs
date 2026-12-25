using System.Net;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels.Shell;

namespace Aw.Sindri.Ui.Frames.Pages.Tests.Views;

/// <summary>The Agents page's state buttons in a real window (#3058): Go to Workflows on empty, Restart on unreadable/disabled, and Try again on stale, problem and unavailable states.</summary>
[Lane(TestLane.Integration)]
public sealed class AgentsStateButtonsViewTests : FrameHost
{
    private async Task<(Window Window, ViewModels.Shell.ShellViewModel Shell)> Open()
    {
        var (window, shell) = await Connected(width: 1440, height: 900);
        shell.GoTo(PageId.Agents);
        return (window, shell);
    }

    private static void Click(Window window, string name) => Named<Button>(window, name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    [Fact]
    public Task Empty_page_button_opens_Workflows() => OnUi(async () =>
    {
        Server.SessionAnswer = RouteAnswer.Api("sessions", "empty");
        var (window, shell) = await Open();

        await Until(window, () => shell.Agents.IsEmpty);
        Assert.True(Visible(window, "AgentsGoToWorkflows"));

        Click(window, "AgentsGoToWorkflows");
        Settle(window);

        Assert.Equal(PageId.Workflows, shell.CurrentPage);
    });

    [Fact]
    public Task Unreadable_page_shows_Restart_Sindri_hides_stale_Try_again_and_restarts_through_the_shell() => OnUi(async () =>
    {
        Starter = new FakeSindriStarter();
        Server.SessionAnswer = new RouteAnswer(HttpStatusCode.OK, "not json");
        var (window, shell) = await Open();

        await Until(window, () => shell.Agents.IsUnreadable);
        Assert.True(Visible(window, "AgentsRestart"));
        Assert.False(Visible(window, "AgentsRetry"));

        Click(window, "AgentsRestart");
        await Until(window, () => shell.Start.Stage == StartStage.Starting);
    });

    [Fact]
    public Task Restart_refusal_on_agents_page_shows_plain_sentence_without_raw_code() => OnUi(async () =>
    {
        Starter = new FakeSindriStarter();
        Server.SessionAnswer = new RouteAnswer(HttpStatusCode.OK, "not json");
        Server.StopAnswer = RouteAnswer.Problem(HttpStatusCode.Conflict, "SND-SETUP-009", "1 run is open");
        var (window, shell) = await Open();

        await Until(window, () => shell.Agents.IsUnreadable);
        Click(window, "AgentsRestart");
        await Until(window, () => Visible(window, "AgentsRestartNote"));

        var note = Named<TextBlock>(window, "AgentsRestartNote").Text;
        Assert.Contains("Runs are still open", note, StringComparison.Ordinal);
        Assert.DoesNotContain("SND-SETUP-009", note, StringComparison.Ordinal);
    });

    [Fact]
    public Task Stale_and_problem_lines_show_Try_again_and_reread_the_list() => OnUi(async () =>
    {
        Server.SessionAnswer = RouteAnswer.Api("sessions", "problems-source-failed");
        var (window, shell) = await Open();

        await Until(window, () => shell.Agents.HasProblems);
        Assert.True(Visible(window, "AgentsProblemsRetry"));

        Server.SessionAnswer = RouteAnswer.Api("sessions", "fixture-three-providers");
        Click(window, "AgentsProblemsRetry");
        await Until(window, () => !shell.Agents.HasProblems);

        Server.SessionAnswer = RouteAnswer.Problem(HttpStatusCode.InternalServerError, "SND-TEST-500", "boom");
        await shell.Agents.Refresh(shell.Health.ApiUrl()!, Token);
        Settle(window);
        Assert.True(Visible(window, "AgentsRetry"));

        Server.SessionAnswer = RouteAnswer.Api("sessions", "fixture-three-providers");
        Click(window, "AgentsRetry");
        await Until(window, () => !shell.Agents.IsStale);
    });

    [Fact]
    public Task Unavailable_states_show_Try_again_that_rereads_the_list() => OnUi(async () =>
    {
        Starter = new FakeSindriStarter();
        Server.SessionAnswer = RouteAnswer.Problem("sessions", "disabled");
        var (window, shell) = await Open();

        await Until(window, () => shell.Agents.IsUnavailable);
        Assert.True(Visible(window, "AgentsUnavailableRetry"));

        Server.SessionAnswer = RouteAnswer.Problem("sessions", "proc-unreadable");
        await shell.Agents.Refresh(shell.Health.ApiUrl()!, Token);
        Settle(window);
        Assert.True(Visible(window, "AgentsUnavailableRetry"));

        Server.SessionAnswer = RouteAnswer.Api("sessions", "fixture-three-providers");
        Click(window, "AgentsUnavailableRetry");
        await Until(window, () => !shell.Agents.IsUnavailable);
    });
}
