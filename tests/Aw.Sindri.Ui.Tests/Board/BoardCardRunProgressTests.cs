using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Contracts.Workflows;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Board;
using Aw.Sindri.Ui.Views.Board;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Board;

/// <summary>Live workflow step progress, elapsed time, heartbeat/stale transitions, detail progress strip, and workflow-run link (issue 5726).</summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class BoardCardRunProgressTests
{
    private static readonly Uri _url = new("http://127.0.0.1:7410/");
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static BoardCardRunSummaryView RunningSample(DateTimeOffset t0) => new(
        "stage-build@2:7",
        "stage-build",
        "running",
        Error: null,
        StartedAt: t0,
        EndedAt: null,
        CurrentStepId: "bugfix",
        CurrentStepTitle: "bugfix",
        CurrentStepStartedAt: t0.AddMinutes(2),
        CompletedSteps: 1,
        TotalSteps: 3,
        LastActivityAt: t0.AddMinutes(16).AddSeconds(-8),
        StaleAfterSeconds: 120,
        Steps:
        [
            new BoardCardRunStepView("plan", "Plan", "succeeded", t0, t0.AddMinutes(2), 120),
            new BoardCardRunStepView("bugfix", "bugfix", "running", t0.AddMinutes(2)),
            new BoardCardRunStepView("review_2", "Review PR", "pending"),
        ]);

    [Fact]
    public void Running_and_stale_run_progress_tracks_step_elapsed_heartbeat_and_open_run_link()
    {
        var t0 = BoardSamples.Noon;
        var clock = new FakeTimeProvider(t0.AddMinutes(16));
        string? openedRun = null;
        var ports = new BoardCardPorts(static (_, _) => Task.FromResult<Error?>(null), static (_, _) => Task.FromResult(false), OpenWorkflowRun: id => openedRun = id, Clock: clock);
        var summary = RunningSample(t0);

        var card = new BoardCardViewModel(BoardSamples.Card("crd_1", "In Progress", "Live progress") with { LatestRun = summary }, ports);
        Assert.Equal((true, true, false, false, false), (card.HasLatestRun, card.IsRunChipRunning, card.IsRunChipStale, card.IsRunChipWaiting, card.IsRunChipSucceeded));
        Assert.Equal("⚡ Running bugfix · 14m · active 8s ago", card.LatestRunText);
        Assert.Equal(("STEPS · 1/3", "active 8s ago", false, true), (card.RunProgressHeader, card.RunActivityText, card.IsRunActivityStale, card.HasRunSteps));
        Assert.Equal(["2m", "14m", string.Empty], card.RunSteps.Select(static s => s.DurationText), StringComparer.Ordinal);
        Assert.Equal(["✓", "⚡", "○"], card.RunSteps.Select(static s => s.Glyph), StringComparer.Ordinal);

        Assert.Equal((true, "Open workflow-run/stage-build@2:7"), (card.CanOpenWorkflowRun, card.OpenWorkflowRunTip));
        card.OpenWorkflowRun();
        Assert.Equal("stage-build@2:7", openedRun);

        // Advance clock past stale threshold -> chip and active step flip amber/stale
        clock.Advance(TimeSpan.FromMinutes(3));
        card.RefreshRunProgress();
        Assert.Equal((false, true, true), (card.IsRunChipRunning, card.IsRunChipStale, card.IsRunActivityStale));
        Assert.Equal(("⚠ Running bugfix · 17m · quiet 3m", "⚠ quiet 3m"), (card.LatestRunText, card.RunActivityText));
        Assert.Equal((true, false, "⚠"), (card.RunSteps[1].IsStale, card.RunSteps[1].IsRunning, card.RunSteps[1].Glyph));
    }

    [Fact]
    public void A_run_queued_for_a_lock_says_so_and_is_neither_quiet_nor_waiting_on_you()
    {
        var t0 = BoardSamples.Noon;
        var ports = new BoardCardPorts(static (_, _) => Task.FromResult<Error?>(null), static (_, _) => Task.FromResult(false), Clock: new FakeTimeProvider(t0.AddMinutes(19)));
        var queued = RunningSample(t0) with { LockWait = new BoardCardLockWaitView("qa-stack", t0.AddMinutes(7)), LastActivityAt = t0 };

        var card = new BoardCardViewModel(BoardSamples.Card("crd_queued", "In Progress", "Queued") with { LatestRun = queued }, ports);

        Assert.Equal((true, false, false, "⏳ Queued for the QA stack · 12m · bugfix"), (card.IsRunChipRunning, card.IsRunChipStale, card.IsRunChipWaiting, card.LatestRunText));
        Assert.Contains("Queued for the QA stack 12m", card.LatestRunTooltip, StringComparison.Ordinal);
    }

    [Fact]
    public void A_step_that_waits_for_the_cards_agent_says_the_reason_and_is_not_quiet()
    {
        var t0 = BoardSamples.Noon;
        const string reason = "Waiting for the card's agent to finish its turn.";
        var ports = new BoardCardPorts(static (_, _) => Task.FromResult<Error?>(null), static (_, _) => Task.FromResult(false), Clock: new FakeTimeProvider(t0.AddMinutes(19)));
        var waiting = RunningSample(t0) with { SeatWait = new BoardCardSeatWaitView(reason, t0.AddMinutes(7)), LastActivityAt = t0 };

        var card = new BoardCardViewModel(BoardSamples.Card("crd_seat", "In Progress", "Waits") with { LatestRun = waiting }, ports);

        Assert.Equal((false, true, $"⏳ {reason} · 12m"), (card.IsRunChipStale, card.ShowsRunChip, card.LatestRunText));
        Assert.Contains($"{reason} 12m", card.LatestRunTooltip, StringComparison.Ordinal);
        var said = BoardSamples.Card("crd_line", "In Progress", "Waits") with { LatestRun = waiting, Status = new CardStatusView("waiting", "quiet", reason, Since: null, NeedsYou: false) };
        Assert.False(new BoardCardViewModel(said, ports).ShowsRunChip);   // the line says it: once is enough
    }

    [Fact]
    public void A_failing_pull_request_does_not_hide_the_question_of_a_waiting_run()
    {
        var t0 = BoardSamples.Noon;
        var ports = new BoardCardPorts(static (_, _) => Task.FromResult<Error?>(null), static (_, _) => Task.FromResult(false), Clock: new FakeTimeProvider(t0.AddMinutes(19)));

        var card = new BoardCardViewModel(
            BoardSamples.Card("crd_wait", "To Do", "Interview", BoardSamples.Pr(40, ci: "fail")) with { LatestRun = RunningSample(t0) with { Status = "waiting", WaitingQuestion = "Unblock?" } },
            ports);

        Assert.Equal((false, true, "Waiting on you: Unblock?"), (card.IsFailed, card.IsWaiting, card.StopReasonText));
        Assert.Contains(card.Chips, static c => c.Text.Contains("fail", StringComparison.OrdinalIgnoreCase));   // the failure stays on its chip
    }

    [Fact]
    public void Waiting_and_completed_runs_and_board_signature_reflect_step_progress()
    {
        var t0 = BoardSamples.Noon;
        var clock = new FakeTimeProvider(t0.AddMinutes(19));
        var ports = new BoardCardPorts(static (_, _) => Task.FromResult<Error?>(null), static (_, _) => Task.FromResult(false), Clock: clock);
        var running = RunningSample(t0);

        var waitingCard = new BoardCardViewModel(
            BoardSamples.Card("crd_wait", "To Do", "Interview") with
            {
                LatestRun = running with
                {
                    Status = "waiting",
                    WaitingQuestion = "Pick option A or B?",
                    CurrentStepId = "interview",
                    CurrentStepTitle = "interview",
                    CurrentStepStartedAt = t0.AddMinutes(14),
                    LastActivityAt = t0.AddMinutes(14),
                },
            },
            ports);
        Assert.Equal((true, false, false, "⏳ Needs you · interview · 5m"), (waitingCard.IsRunChipWaiting, waitingCard.IsRunChipStale, waitingCard.IsRunChipRunning, waitingCard.LatestRunText));
        Assert.Equal((true, "Waiting on you: Pick option A or B?"), (waitingCard.IsWaiting, waitingCard.StopReasonText));

        var doneSummary = new BoardCardRunSummaryView(
            "stage-build@2:7", "stage-build", "succeeded", Error: null, StartedAt: t0, EndedAt: t0.AddMinutes(6), CompletedSteps: 3, TotalSteps: 3,
            Steps:
            [
                new BoardCardRunStepView("plan", "Plan", "succeeded", t0, t0.AddMinutes(2), 120),
                new BoardCardRunStepView("bugfix", "bugfix", "succeeded", t0.AddMinutes(2), t0.AddMinutes(5), 180),
                new BoardCardRunStepView("review_2", "Review PR", "succeeded", t0.AddMinutes(5), t0.AddMinutes(6), 60),
            ]);
        var doneCard = new BoardCardViewModel(BoardSamples.Card("crd_done", "Done", "Shipped") with { LatestRun = doneSummary }, ports);
        Assert.Equal((true, false, "✓ stage-build · 3/3 · 6m", "STEPS · 3/3", string.Empty), (doneCard.IsRunChipSucceeded, doneCard.HasActiveRun, doneCard.LatestRunText, doneCard.RunProgressHeader, doneCard.RunActivityText));

        var boardA = BoardSamples.Board([BoardSamples.Card("crd_1", "In Progress", "Live") with { LatestRun = running }], [], leftBehind: 0, BoardSamples.Github);
        var boardB = BoardSamples.Board([BoardSamples.Card("crd_1", "In Progress", "Live") with { LatestRun = running with { LastActivityAt = t0.AddMinutes(16) } }], [], leftBehind: 0, BoardSamples.Github);
        Assert.NotEqual(BoardSignature.Of(boardA), BoardSignature.Of(boardB), StringComparer.Ordinal);
        var recovering = running with { Recovery = new StepRecoveryView("reconnecting", 1, 2, t0, "lost") };
        var boardC = BoardSamples.Board([BoardSamples.Card("crd_1", "In Progress", "Live") with { LatestRun = recovering }], [], leftBehind: 0, BoardSamples.Github);
        Assert.NotEqual(BoardSignature.Of(boardA), BoardSignature.Of(boardC), StringComparer.Ordinal);
    }

    [Fact]
    public async Task Card_chip_and_detail_panel_render_step_strip_stale_transition_and_open_run_link()
    {
        var t0 = BoardSamples.Noon;
        var clock = new FakeTimeProvider(t0.AddMinutes(16));
        var board = BoardSamples.Board([BoardSamples.Card("crd_live", "In Progress", "Live progress") with { LatestRun = RunningSample(t0) }], [], leftBehind: 0, BoardSamples.Github);

        _ = await HeadlessUnitTestSession.GetOrStartForAssembly(typeof(BoardCardRunProgressTests).Assembly).Dispatch(async () =>
        {
            var server = new FakeSindriApi();
            server.SeedBoards(board);
            using var hub = new BoardHubViewModel(server, new Preferences(new InMemoryPreferencesStore()), new FakeLauncher(), clock: clock);
            await hub.Refresh(_url, Token);
            string? requestedRun = null;
            hub.WorkflowRunRequested += (_, e) => requestedRun = e.RunId;

            var window = new Window { Content = new BoardView { DataContext = hub }, Width = 1400, Height = 800 };
            try
            {
                window.Show();
                Settle(window);
                AssertLiveAndStaleViews(window, hub, clock, () => requestedRun);
            }
            finally
            {
                window.Close();
                Dispatcher.UIThread.RunJobs();
            }

            return true;
        }, Token);
    }

    private static void AssertLiveAndStaleViews(Window window, BoardHubViewModel hub, FakeTimeProvider clock, Func<string?> requestedRun)
    {
        var cardBorder = window.GetVisualDescendants().OfType<Border>().Single(b => b.Classes.Contains("board-card") && b.DataContext is BoardCardViewModel card && string.Equals(card.Id, "crd_live", StringComparison.Ordinal));
        var chip = cardBorder.GetVisualDescendants().OfType<Border>().Single(b => b.Classes.Contains("board-run-chip"));
        Assert.Contains("running", chip.Classes, StringComparer.Ordinal);
        Assert.Equal("⚡ Running bugfix · 14m · active 8s ago", AutomationProperties.GetName(chip));

        hub.SelectCard(hub.Columns[1].Cards.Single());
        Settle(window);

        window.GetVisualDescendants().OfType<Button>().Single(b => string.Equals(b.Name, "DetailRunStepsToggle", StringComparison.Ordinal)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Settle(window);

        var strip = window.GetVisualDescendants().OfType<Border>().Single(b => string.Equals(b.Name, "DetailRunProgressStrip", StringComparison.Ordinal));
        var header = window.GetVisualDescendants().OfType<TextBlock>().Single(t => string.Equals(t.Name, "DetailRunProgressHeader", StringComparison.Ordinal));
        var activity = window.GetVisualDescendants().OfType<TextBlock>().Single(t => string.Equals(t.Name, "DetailRunActivityText", StringComparison.Ordinal));
        var pills = strip.GetVisualDescendants().OfType<Border>().Where(b => b.Classes.Contains("board-run-step")).ToList();
        Assert.True(strip.IsEffectivelyVisible);
        Assert.Equal(("STEPS · 1/3", "active 8s ago", 3), (header.Text, activity.Text, pills.Count));
        Assert.Contains("ok", pills[0].Classes, StringComparer.Ordinal);
        Assert.Contains("running", pills[1].Classes, StringComparer.Ordinal);
        Assert.Contains("pending", pills[2].Classes, StringComparer.Ordinal);

        window.GetVisualDescendants().OfType<Button>().Single(b => string.Equals(b.Name, "DetailOpenWorkflowRunButton", StringComparison.Ordinal)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert.Equal("stage-build@2:7", requestedRun());

        clock.Advance(TimeSpan.FromMinutes(3));
        hub.TickRunProgress();
        Settle(window);

        Assert.Contains("attention", chip.Classes, StringComparer.Ordinal);
        Assert.Equal(("⚠ Running bugfix · 17m · quiet 3m", "⚠ quiet 3m"), (AutomationProperties.GetName(chip), activity.Text));
        Assert.Contains("attention", strip.GetVisualDescendants().OfType<Border>().Where(b => b.Classes.Contains("board-run-step")).ElementAt(1).Classes, StringComparer.Ordinal);
    }

    private static void Settle(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }
}
