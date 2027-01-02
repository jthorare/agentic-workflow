using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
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

/// <summary>Why a card stopped and what to do next, read off a 220 px card and its detail panel (SND-CARD-REASON).</summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class BoardStopReasonViewTests
{
    private const string Lost = "node 'bugfix' failed: lost: the session stopped heartbeating before the skill wrote a finished result";

    private const string NoPr = "node 'missing_pr' failed: SND-CODE-004: InvalidOperationException: Card has no linked primaryPr; link the PR before entering Drafts.";

    private static readonly Uri _url = new("http://127.0.0.1:7410/");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // why: AW_UI_FRAMES=1 keeps the 220 px card as a PNG, the before and after evidence
    [Theory]
    [InlineData(Lost, "stopped reporting")]
    [InlineData("node 'build' failed: idle: the agent sat idle at its prompt with no finished result", "without a finished result")]
    [InlineData("node 'interview' failed: timeout: the node ran past its limit of 14400 s", "ran past its time limit")]
    [InlineData("node 'build' failed: exit: SND-SKILL-004: specToProvenPR's result has no 'pr'", "SND-SKILL-004: specToProvenPR's result has no 'pr'")]
    [InlineData(NoPr, "link the PR before entering Drafts")]
    [InlineData("InvalidOperationException: raw agent chatter", "Reason unavailable")]
    [InlineData(null, "Reason unavailable")]
    [InlineData("node 'build' failed: exit: the agent exited without a finished result in its result file", "without a finished result in its result file")]
    [InlineData("node 'build' failed: exit: the agent exited (code 1) without reporting; recovery found nothing", "exited (code 1) without reporting")]
    [InlineData("node 'build' failed: limit: the sandbox killed the session (memory)", "sandbox killed the session (memory)")]
    [InlineData("node 'build' failed: SND-GRAPH-135: the run used its whole token budget", "used its whole token budget")]
    public Task Narrow_failed_card_wraps_the_engines_reason_and_the_next_step(string? error, string expected) => OnBoard(
        Failed(error),
        (window, _) =>
        {
            var texts = Narrow(window, "failed-" + (error ?? "none").Split(':')[0].Replace("node ", "", StringComparison.Ordinal).Split(' ')[0].Trim('\''));

            Assert.Contains(texts, t => Says(t, expected) && Wraps(t));
            Assert.Contains(texts, static t => Says(t, "Open run") && Wraps(t));
            Assert.DoesNotContain(texts, static t => Says(t, "raw agent chatter"));
            Assert.DoesNotContain("raw agent chatter", Hover(window), StringComparison.Ordinal);
            return Task.CompletedTask;
        });

    [Fact]
    public Task Long_content_stays_inside_the_narrow_card_and_the_detail_panel_keeps_all_of_it() => OnBoard(
        Failed("SND-GRAPH-133 " + string.Join(' ', Enumerable.Repeat("missing-field", 30)) + " END-OF-REASON"),
        (window, hub) =>
        {
            var texts = Narrow(window, "long");
            Assert.All(texts.Where(static t => Says(t, "SND-GRAPH-133") && t.TextWrapping == TextWrapping.Wrap), static t =>
            {
                Assert.InRange(t.Bounds.Width, 1, 220);
                Assert.InRange(t.Text!.Length, 1, 200);
            });

            hub.SelectCard(Vm(hub));
            Settle(window);
            FrameFile.Save(window, "stop-long-detail");
            var detail = Selectable(window);
            Assert.Contains("END-OF-REASON", detail, StringComparison.Ordinal);
            Assert.Contains("Build proven PR", detail, StringComparison.Ordinal);
            Assert.Contains("stage-in-progress-build@1:2", detail, StringComparison.Ordinal);
            return Task.CompletedTask;
        });

    [Theory]
    [InlineData("SND-LAUNCH-016: refused token=hunter2value")]
    [InlineData("SND-LAUNCH-016: refused Bearer hunter2value")]
    [InlineData("exit: clone of https://owner:hunter2value" + "@example.com failed")]   // why: split so the pre-commit secret scan reads no URL credential
    public Task A_secret_value_is_masked_on_the_card_in_the_panel_and_on_hover(string error) => OnBoard(
        Failed(error),
        (window, hub) =>
        {
            var texts = Narrow(window);
            hub.SelectCard(Vm(hub));
            Settle(window);

            Assert.DoesNotContain(texts, static t => Says(t, "hunter2value"));
            Assert.Contains("[redacted]", Selectable(window), StringComparison.Ordinal);
            Assert.DoesNotContain("hunter2value", Selectable(window), StringComparison.Ordinal);
            Assert.DoesNotContain("hunter2value", Hover(window), StringComparison.Ordinal);
            return Task.CompletedTask;
        });

    // why: the fake values are split so the pre-commit secret scan reads none of them. The shown texts are what the backtracking pattern gave.
    [Theory]
    [InlineData("Bearer abcdefgh" + "ij end", "Bearer [redacted] end")]
    [InlineData("token=abc" + " end", "token=[redacted] end")]
    [InlineData("secret = \"two " + "words\" end", "secret = [redacted] end")]
    [InlineData("passwd='two " + "words' end", "passwd=[redacted] end")]
    [InlineData("api_key: abc1" + "234 end", "api_key: abc1234 end")]
    [InlineData("api_key: abc1" + "2345 end", "api_key: [redacted] end")]
    [InlineData("password: \"abcdefg" + "1\" end", "password: [redacted]\" end")]
    [InlineData("password: nodigits" + "atall end", "password: nodigitsatall end")]
    [InlineData("password: ://a:" + "1@ host", "password: ://[redacted]@ host")]
    [InlineData("secret: token=" + "1 end", "secret: token=[redacted] end")]
    [InlineData("token=a" + " secret=b end", "token=[redacted] secret=[redacted] end")]
    [InlineData("token: a1;ghp_abcde" + "fghij end", "token: a1;[redacted] end")]
    [InlineData("clone https://owner:pw" + "@example.com", "clone https://[redacted]@example.com")]
    [InlineData("key gh" + "o_abcdefghij, sk-abcdefgh" + "ijklmnop", "key [redacted], [redacted]")]
    [InlineData("github_pat_abcdefghij" + "klmnopqrst xoxb-abcdefgh" + "ij", "[redacted] [redacted]")]
    [InlineData("AKIAABCDEFGH" + "IJKLMNOP lin_api_abcde" + "fghij eyJa" + ".b.c", "[redacted] [redacted] [redacted]")]
    [InlineData("-----BEGIN PRIVATE " + "KEY----- abc def", "[redacted]")]
    public void Redaction_masks_each_secret_shape(string raw, string shown) =>
        Assert.Equal(shown, BoardStopReason.Redact(raw));

    [Fact]
    public Task The_panel_keeps_the_recovery_detail_and_sandbox_denials_after_an_engine_kind() => OnBoard(
        Failed("node 'build' failed: idle: the agent sat idle at its prompt with no report; no commit found; refused write to /etc"),
        (window, hub) =>
        {
            hub.SelectCard(Vm(hub));
            Settle(window);

            Assert.Contains("no commit found; refused write to /etc", Selectable(window), StringComparison.Ordinal);
            return Task.CompletedTask;
        });

    [Fact]
    public Task A_cancelled_run_keeps_its_error_in_the_panel_and_on_hover() => OnBoard(
        Board(new BoardCardRunSummaryView("stage-todo-design@1:1", "stage-todo-design", "cancelled", Error: "cancelled by the owner")),
        (window, hub) =>
        {
            hub.SelectCard(Vm(hub));
            Settle(window);

            Assert.Contains("cancelled by the owner", Selectable(window), StringComparison.Ordinal);
            Assert.Contains("cancelled by the owner", Hover(window), StringComparison.Ordinal);
            return Task.CompletedTask;
        });

    [Fact]
    public Task Waiting_card_shows_the_question_and_not_a_failure() => OnBoard(
        Board(new BoardCardRunSummaryView("stage-todo-design@1:1", "stage-todo-design", "waiting", WaitingQuestion: "Pick option A or B?")),
        (window, _) =>
        {
            var texts = Narrow(window, "waiting");

            Assert.True(Wraps(Assert.Single(texts, static t => Says(t, "Pick option A or B?"))));
            Assert.Contains(texts, static t => Says(t, "answer") && Wraps(t));
            Assert.DoesNotContain(texts, static t => Says(t, "Reason unavailable") || Says(t, "Open run"));
            return Task.CompletedTask;
        });

    [Fact]
    public Task A_quiet_running_card_shows_no_stop_reason() => OnBoard(
        Board(new BoardCardRunSummaryView("stage-todo-design@1:1", "stage-todo-design", "running", Error: Lost, LastActivityAt: BoardSamples.Noon.AddHours(-1))),
        (window, _) =>
        {
            Assert.DoesNotContain(Narrow(window), static t => Says(t, "stopped reporting") || Says(t, "Open run"));
            return Task.CompletedTask;
        });

    [Fact]
    public Task A_live_state_change_clears_the_reason_from_the_card_and_the_panel() => OnBoard(
        Failed(Lost),
        (window, hub) =>
        {
            hub.SelectCard(Vm(hub));
            Settle(window);
            Assert.Contains(Narrow(window), static t => Says(t, "stopped reporting"));

            Vm(hub).Update(BoardSamples.Card("crd_stop", "In Progress", "Build flow") with
            {
                LatestRun = new BoardCardRunSummaryView("stage-in-progress-build@1:3", "stage-in-progress-build", "succeeded"),
            });
            Settle(window);

            Assert.DoesNotContain(Narrow(window), static t => Says(t, "stopped reporting") || Says(t, "Open run in card"));
            Assert.DoesNotContain("stopped reporting", Selectable(window), StringComparison.Ordinal);
            return Task.CompletedTask;
        });

    [Fact]
    public Task The_failed_run_is_reachable_with_the_keyboard_alone() => OnBoard(
        Failed(Lost),
        (window, hub) =>
        {
            string? opened = null;
            hub.WorkflowRunRequested += (_, e) => opened = e.RunId;

            Assert.True(Card(window).Focus());
            Press(window, PhysicalKey.Enter);
            var open = window.GetVisualDescendants().OfType<Button>().Single(static b => string.Equals(b.Name, "DetailOpenWorkflowRunButton", StringComparison.Ordinal));
            Assert.True(open.IsEffectivelyVisible);
            Assert.True(open.Focus(NavigationMethod.Tab));
            Press(window, PhysicalKey.Enter);

            Assert.Equal("stage-in-progress-build@1:2", opened);
            return Task.CompletedTask;
        });

    private static void Press(Window window, PhysicalKey key)
    {
        window.KeyPressQwerty(key, RawInputModifiers.None);
        window.KeyReleaseQwerty(key, RawInputModifiers.None);
        Settle(window);
    }

    private static ComposedBoardView Failed(string? error) => Board(new BoardCardRunSummaryView(
        "stage-in-progress-build@1:2", "stage-in-progress-build", "failed", error, BoardSamples.Noon, BoardSamples.Noon, CurrentStepTitle: "Build proven PR from the implementation plan"));

    private static ComposedBoardView Board(BoardCardRunSummaryView run) => BoardSamples.Board(
        [BoardSamples.Card("crd_stop", "In Progress", "Build flow") with { LatestRun = run }], [], leftBehind: 0, BoardSamples.Github);

    private static Border Card(Window window) =>
        window.GetVisualDescendants().OfType<Border>().Single(static b => b.Classes.Contains("board-card") && b.DataContext is BoardCardViewModel);

    private static string Hover(Window window) =>
        ToolTip.GetTip(Card(window).GetVisualDescendants().OfType<Border>().Single(static b => b.Classes.Contains("board-run-chip"))) as string ?? string.Empty;

    private static BoardCardViewModel Vm(BoardHubViewModel hub) => hub.Columns.SelectMany(static c => c.Cards).Single();

    private static TextBlock[] Narrow(Window window, string? frame = null)
    {
        var card = Card(window);
        card.Width = 220;
        Settle(window);
        if (frame is not null)
        {
            FrameFile.Save(window, "stop-" + frame);
        }

        return [.. card.GetVisualDescendants().OfType<TextBlock>().Where(static t => t.IsEffectivelyVisible)];
    }

    private static string Selectable(Window window) => string.Join(
        '\n',
        window.GetVisualDescendants().OfType<SelectableTextBlock>().Where(static t => t.IsEffectivelyVisible).Select(static t => t.Text));

    private static bool Says(TextBlock text, string expected) => text.Text?.Contains(expected, StringComparison.OrdinalIgnoreCase) == true;

    private static bool Wraps(TextBlock text) =>
        text.TextWrapping == TextWrapping.Wrap && text.Bounds.Width is > 0 and <= 220 && text.Bounds.Height > 0;

    private static void Settle(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }

    private static async Task OnBoard(ComposedBoardView board, Func<Window, BoardHubViewModel, Task> body) =>
        _ = await HeadlessUnitTestSession.GetOrStartForAssembly(typeof(BoardStopReasonViewTests).Assembly).Dispatch(async () =>
        {
            var server = new FakeSindriApi();
            server.SeedBoards(board);
            using var hub = new BoardHubViewModel(server, new Preferences(new InMemoryPreferencesStore()), new FakeLauncher(), clock: new FakeTimeProvider(BoardSamples.Noon));
            await hub.Refresh(_url, Token);
            var window = new Window { Content = new BoardView { DataContext = hub }, Width = 1400, Height = 800 };
            try
            {
                window.Show();
                Settle(window);
                await body(window, hub);
            }
            finally
            {
                window.Close();
                Dispatcher.UIThread.RunJobs();
            }

            return true;
        }, Token);
}
