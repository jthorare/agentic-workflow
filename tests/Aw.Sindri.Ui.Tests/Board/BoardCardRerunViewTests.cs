using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Board;
using Aw.Sindri.Ui.Views.Board;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Board;

/// <summary>Issue 5976: the "Continue" and "Run again" buttons in the card detail panel, pressed with the keyboard.</summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class BoardCardRerunViewTests
{
    private const string Lost = "node 'build' failed: lost: snd-1 stopped heartbeating. Answer the saved question: Which base branch?";

    private static readonly Uri _url = new("http://127.0.0.1:7410/");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("DetailContinueStep", "Continue Build proven PR", 1)]
    [InlineData("DetailRunAgain", "Run again from Build proven PR", 0)]
    public Task A_cut_off_step_shows_its_question_and_each_button_sends_its_own_re_run(string button, string name, int continued) => OnPanel("In Progress", Lost, (window, server) =>
    {
        FrameFile.Save(window, "card-rerun");
        var pressed = Named<Button>(window, button);
        Assert.True(pressed.IsEffectivelyVisible);
        Assert.Equal(name, AutomationProperties.GetName(pressed));
        Assert.Contains("It was waiting on: Which base branch?", Named<SelectableTextBlock>(window, "DetailStopReason").Text, StringComparison.Ordinal);

        Assert.True(pressed.Focus(NavigationMethod.Tab));
        window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        window.KeyReleaseQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        Settle(window);

        Assert.Equal([("stage-build@1:2", "build")], server.RerunWorkflowRuns);
        Assert.Equal(continued, server.ContinuedWorkflowRuns.Count);
        Assert.False(Named<Button>(window, "DetailContinueStep").IsEffectivelyEnabled);
        Assert.False(Named<Button>(window, "DetailRunAgain").IsEffectivelyEnabled);
        Assert.True(Named<TextBlock>(window, "DetailRerunStatus").IsEffectivelyVisible);
    });

    [Theory]
    [InlineData("In Progress", "node 'build' failed: SND-CODE-004: boom", true)]
    [InlineData("Done", Lost, false)]
    public Task Another_failure_offers_only_run_again_and_a_done_card_offers_neither(string column, string error, bool again) => OnPanel(column, error, (window, _) =>
    {
        Assert.Equal(again, Named<Button>(window, "DetailRunAgain").IsEffectivelyVisible);
        Assert.False(Named<Button>(window, "DetailContinueStep").IsEffectivelyVisible);
    });

    [Fact]
    public Task A_failed_code_step_says_on_the_button_that_the_run_starts_over() => OnPanel("In Progress", "node 'missing_pr' failed: SND-CODE-004: boom", (window, _) =>
    {
        FrameFile.Save(window, "card-rerun-start");
        var button = Named<Button>(window, "DetailRunAgain");

        Assert.Equal("Run again from the start", button.Content);
        Assert.Equal("Run again from the start, at Build proven PR", AutomationProperties.GetName(button));
        Assert.Contains("Finished steps run again too", ToolTip.GetTip(button) as string, StringComparison.Ordinal);
    });

    private static T Named<T>(Window window, string name)
        where T : Control => window.GetVisualDescendants().OfType<T>().Single(c => string.Equals(c.Name, name, StringComparison.Ordinal));

    private static void Settle(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }

    private static async Task OnPanel(string column, string error, Action<Window, FakeSindriApi> body) =>
        _ = await HeadlessUnitTestSession.GetOrStartForAssembly(typeof(BoardCardRerunViewTests).Assembly).Dispatch(async () =>
        {
            var server = new FakeSindriApi();
            var run = new BoardCardRunSummaryView("stage-build@1:2", "stage-build", "failed", error, BoardSamples.Noon, BoardSamples.Noon, Steps: [new BoardCardRunStepView("build", "Build proven PR", "failed")]);
            server.SeedBoards(BoardSamples.Board([BoardSamples.Card("crd_1", column, "Build flow") with { LatestRun = run }], [], leftBehind: 0, BoardSamples.Github));
            using var hub = new BoardHubViewModel(server, new Preferences(new InMemoryPreferencesStore()), new FakeLauncher(), clock: new FakeTimeProvider(BoardSamples.Noon));
            await hub.Refresh(_url, Token);
            hub.SelectCard(hub.Columns.SelectMany(static c => c.All).Single());
            var window = new Window { Content = new BoardView { DataContext = hub }, Width = 1400, Height = 800 };
            try
            {
                window.Show();
                Settle(window);
                body(window, server);
            }
            finally
            {
                window.Close();
                Dispatcher.UIThread.RunJobs();
            }

            return true;
        }, Token);
}
