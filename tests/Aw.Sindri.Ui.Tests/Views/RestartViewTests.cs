using System.Net;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Shell;
using Aw.Sindri.Ui.Views.Shell;

namespace Aw.Sindri.Ui.Tests.Views;

/// <summary>
/// The window from a click on Restart Sindri (issue 6615): the old Sindri can stop answering before it has answered the
/// stop call, or give the app no status it can read at all (issue 6635). AW_UI_FRAMES=1 keeps the frames as 6615-*.png.
/// </summary>
[Lane(TestLane.Integration)]
public sealed class RestartViewTests : FrameHost
{
    private const string OpenRuns = """{"title":"SND-SETUP-009","detail":"1 run is open"}""";

    private readonly FakeSindriStarter _starter = new();
    private readonly TaskCompletionSource _stopAnswered = new(TaskCreationOptions.RunContinuationsAsynchronously);

    [Fact]
    public Task A_Sindri_that_stops_answering_before_the_stop_call_answers_is_Restarting_never_Not_running() => OnUi(async () =>
    {
        var (window, shell) = await Clicked();
        var bar = Named<TopBar>(window, "TopBar");
        Assert.Equal((true, false, false), (Visible(window, "UnreadableBanner"), Visible(window, "NotRunningPanel"), Named<Button>(window, "UnreadableRestart").IsEffectivelyEnabled));
        Assert.True(shell.RestartSindri().IsCompleted);   // a second click does nothing

        await GoDown(window, shell);
        Frame(window, "asked", "6615-");
        Assert.Equal(("Starting", Labels.RestartingSindri, "Starting"), (Text(window, "NotRunningText"), Text(window, "StartMessageText"), Text(bar, "HealthPillText")));
        Assert.Equal((false, false, true), (Visible(window, "StartSindriButton"), Visible(window, "NotRunningMark"), Visible(window, "StartingSpinner")));
        Assert.StartsWith("Starting", shell.Pill.ProcessWord, StringComparison.Ordinal);
        Assert.Equal(0, _starter.Starts);

        _stopAnswered.SetResult();
        await Until(window, () => _starter.Starts == 1, "the new Sindri was never started");
        Assert.Equal(("Starting", Labels.RestartingSindri, false), (Text(window, "NotRunningText"), Text(window, "StartMessageText"), Visible(window, "StartSindriButton")));
    });

    [Fact]
    public Task A_refused_stop_after_Sindri_stopped_answering_says_why_and_claims_no_restart() => OnUi(async () =>
    {
        Server.StopAnswer = new RouteAnswer(HttpStatusCode.Conflict, OpenRuns);
        var (window, shell) = await Clicked();
        await GoDown(window, shell);

        _stopAnswered.SetResult();
        await Until(window, () => !shell.Start.IsRestarting, "the restart never ended");
        Frame(window, "refused", "6615-");
        Assert.Equal(("Not running", "Runs are still open. Restart again when they have ended.", "Not running"), (Text(window, "NotRunningText"), Text(window, "StartMessageText"), Text(Named<TopBar>(window, "TopBar"), "HealthPillText")));
        Assert.Equal((true, false, 0), (Visible(window, "StartSindriButton"), Visible(window, "StartingSpinner"), _starter.Starts));

        Server.ComeUp();
        Records.Write(A.Record());
        await Advancing(window, () => shell.State == ShellState.Normal);
        await GoDown(window, shell);
        Assert.Equal(Labels.StartSentence, Text(window, "StartMessageText"));   // a later outage does not repeat the refusal
    });

    [Fact]
    public Task A_refused_stop_while_Sindri_answers_says_why_on_the_banner_alone() => OnUi(async () =>
    {
        Server.StopAnswer = new RouteAnswer(HttpStatusCode.Conflict, OpenRuns);
        var (window, shell) = await Clicked();

        _stopAnswered.SetResult();
        await Until(window, () => !shell.Start.IsRestarting, "the restart never ended");
        Assert.Equal("Runs are still open. Restart again when they have ended.", Text(window, "RestartProblemText"));
        Assert.Equal((true, false, 0), (Visible(window, "UnreadableBanner"), Visible(window, "NotRunningPanel"), _starter.Starts));
    });

    [Fact]
    public Task A_stop_call_that_never_answers_does_not_keep_Start_Sindri_away() => OnUi(async () =>
    {
        var (window, shell) = await Clicked();
        await GoDown(window, shell);

        await Until(
            window,
            () =>
            {
                Clock.Advance(TimeSpan.FromSeconds(1));
                return Visible(window, "StartSindriButton");
            },
            "Start Sindri never came back");
        Assert.Equal(("Not running", Labels.StartSentence), (Text(window, "NotRunningText"), Text(window, "StartMessageText")));
    });

    [Fact]
    public Task An_app_that_never_read_a_status_restarts_the_Sindri_that_gave_the_unreadable_answer() => OnUi(async () =>
    {
        (Starter, Server.UnreadableStatus) = (_starter, true);
        var (window, _) = await Connected(width: 1000, height: 700);

        Named<Button>(window, "UnreadableRestart").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Until(window, () => _starter.Starts == 1, "the new Sindri was never started");
        Assert.Equal(A.Record().Url, Server.RestartedAt);
    });

    [Fact]
    public Task The_restart_goes_to_the_address_of_the_unreadable_answer_not_to_the_last_good_one() => OnUi(async () =>
    {
        Starter = _starter;
        var (window, shell) = await Connected(width: 1000, height: 700);
        var second = A.Record(port: 7411);
        Server.UnreadableStatus = true;
        Records.Write(second);
        await Advancing(window, () => shell.State == ShellState.Unreadable);

        Named<Button>(window, "UnreadableRestart").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Until(window, () => _starter.Starts == 1, "the new Sindri was never started");
        Assert.Equal(second.Url, Server.RestartedAt);
    });

    [Fact]
    public Task With_no_address_to_ask_the_restart_names_the_command_instead_of_doing_nothing() => OnUi(async () =>
    {
        (ServeUp, Starter) = (false, _starter);
        var (_, shell) = await Connected();

        await shell.RestartSindri();
        Assert.Contains("sindri restart", shell.Start.RestartProblem, StringComparison.Ordinal);
        Assert.Null(Server.RestartedAt);
    });

    private static string Text(Avalonia.Visual within, string name) => Named<TextBlock>(within, name).Text ?? string.Empty;

    // Sindri answers but can't be read; then Restart Sindri is pressed and its stop call is held back.
    private async Task<(ShellWindow Window, ShellViewModel Shell)> Clicked()
    {
        (Starter, Server.RestartGate) = (_starter, _stopAnswered);
        var (window, shell) = await Connected(width: 1000, height: 700);
        Server.Refusal = ("SND-AUTH-001", "sample refusal");
        Server.GoDown();
        Server.ComeUp();   // the same process: only its stream dropped
        await Advancing(window, () => shell.State == ShellState.Unreadable);
        Server.Refusal = null;

        Named<Button>(window, "UnreadableRestart").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Settle(window);
        return (window, shell);
    }

    private async Task GoDown(Window window, ShellViewModel shell)
    {
        Server.GoDown();
        Records.Remove();
        await Advancing(window, () => shell.State == ShellState.NotRunning);
    }

    private Task Advancing(Window window, Func<bool> condition) => Until(window, () =>
    {
        if (!condition())
        {
            Clock.Advance(HealthViewModel.RetryEvery);
        }

        return condition();
    });
}
