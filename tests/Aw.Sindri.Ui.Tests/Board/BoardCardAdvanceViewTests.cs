using System.Globalization;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Board;
using Aw.Sindri.Ui.Views.Board;

namespace Aw.Sindri.Ui.Tests.Board;

/// <summary>Issue 6340: the question a card asks before it advances into Done, pressed with the keyboard on the card and in the detail panel.</summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class BoardCardAdvanceViewTests
{
    private static readonly Uri _url = new("http://127.0.0.1:7410/");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private readonly FakeSindriApi _server = new();

    // In Review: a draft, and a PR with no known state. Done: a draft, a PR with no known state, a merged one with a session, and no PR.
    private static ComposedBoardView Served { get; } = BoardSamples.Board(
        [
            Linked("crd_draft", "In Review", "Rate limit the export", BoardSamples.Pr(41, draft: true), sessions: 1),
            Linked("crd_unknown", "In Review", "Add the audit log", sessions: 1),
            Linked("crd_done_draft", "Done", "Sort the invoices", BoardSamples.Pr(43, draft: true)),
            Linked("crd_done_unknown", "Done", "Tidy the settings page"),
            Linked("crd_done_merged", "Done", "Sign in with email links", sessions: 1) with { PrMerged = true },
            BoardSamples.Card("crd_done_plain", "Done", "Order new chairs", sessions: 1),
        ],
        [],
        leftBehind: 0,
        BoardSamples.Github);

    private static BoardCardView Linked(string id, string column, string title, BoardPrStatusView? pr = null, int sessions = 0)
    {
        var card = BoardSamples.Card(id, column, title, pr, sessions: sessions, working: 0);
        return card with { Card = card.Card with { PrimaryPr = pr?.Pr ?? "acme/app#42" } };
    }

    [Fact]
    public Task Each_answer_on_the_card_does_what_it_says() => OnBoard(async (window, hub) =>
    {
        var draft = Vm(hub, "crd_draft");
        FrameFile.Save(window, "advance-done-cards");
        await draft.RunPrimaryQuickActionAsync(Token);
        await Vm(hub, "crd_unknown").RunPrimaryQuickActionAsync(Token);
        Settle(window);
        FrameFile.Save(window, "advance-question");

        Press(window, Answer(Face(window, "crd_draft"), "Keep the card in In Review"), PhysicalKey.Enter);
        Assert.Equal((false, "In Review"), (draft.IsAskingAdvance, draft.Column));
        Assert.Same(Face(window, "crd_draft"), window.FocusManager?.GetFocusedElement());

        await draft.RunPrimaryQuickActionAsync(Token);
        Settle(window);
        Press(window, Answer(Face(window, "crd_draft"), "Keep the card in In Review"), PhysicalKey.Escape);
        Assert.False(draft.IsAskingAdvance);

        await draft.RunPrimaryQuickActionAsync(Token);
        Settle(window);
        Press(window, Answer(Face(window, "crd_draft"), "Yes, move to Done"), PhysicalKey.Enter);
        Assert.Equal("Done", draft.Column);
        Assert.Same(Face(window, "crd_draft"), window.FocusManager?.GetFocusedElement());
    });

    [Fact]
    public Task The_detail_panel_asks_the_same_question() => OnBoard(async (window, hub) =>
    {
        var card = Vm(hub, "crd_unknown");
        hub.SelectCard(card);
        await card.RunPrimaryQuickActionAsync(Token);
        Settle(window);
        FrameFile.Save(window, "advance-question-panel");
        var panel = window.GetVisualDescendants().OfType<BoardCardDetailPanel>().Single();

        Press(window, Answer(panel, "Keep the card in In Review"), PhysicalKey.Enter);
        Assert.Equal((false, true), (card.IsAskingAdvance, hub.HasSelectedCard));

        await card.RunPrimaryQuickActionAsync(Token);
        Settle(window);
        Press(window, Answer(panel, "Yes, move to Done"), PhysicalKey.Enter);
        Assert.Equal("Done", card.Column);
        Assert.Same(Face(window, "crd_unknown"), window.FocusManager?.GetFocusedElement());
    });

    [Fact]
    public Task The_focus_follows_a_card_that_lands_below_the_fold() => OnBoard(async (window, hub) =>
    {
        await Vm(hub, "crd_last").RunPrimaryQuickActionAsync(Token);
        Settle(window);

        Press(window, Answer(Face(window, "crd_last"), "Yes, move to Done"), PhysicalKey.Enter);

        Assert.Same(Face(window, "crd_last"), window.FocusManager?.GetFocusedElement());
    }, board: BoardSamples.Board(
        [.. Enumerable.Range(0, 60).Select(static i => BoardSamples.Card("crd_old_" + i.ToString(CultureInfo.InvariantCulture), "Done", "Finished work", sessions: 1)), Linked("crd_last", "In Review", "Add the audit log", sessions: 1)],
        [],
        leftBehind: 0,
        BoardSamples.Github));

    [Fact]
    public Task Escape_answers_only_the_card_with_the_focus_or_the_open_panel() => OnBoard(async (window, hub) =>
    {
        var (draft, unknown) = (Vm(hub, "crd_draft"), Vm(hub, "crd_unknown"));
        await draft.RunPrimaryQuickActionAsync(Token);
        await unknown.RunPrimaryQuickActionAsync(Token);
        Settle(window);

        Press(window, Face(window, "crd_unknown"), PhysicalKey.Escape);
        Assert.Equal((true, false), (draft.IsAskingAdvance, unknown.IsAskingAdvance));

        Press(window, Face(window, "crd_done_plain"), PhysicalKey.Escape);
        Assert.True(draft.IsAskingAdvance);   // no question of this card, and no panel to close

        hub.SelectCard(draft);
        Settle(window);
        Press(window, Face(window, "crd_done_plain"), PhysicalKey.Escape);
        Assert.Equal((false, true), (draft.IsAskingAdvance, hub.HasSelectedCard));

        Press(window, Face(window, "crd_done_plain"), PhysicalKey.Escape);
        Assert.False(hub.HasSelectedCard);
    });

    [Fact]
    public Task Escape_leaves_the_question_of_a_filtered_card_and_closes_the_panel() => OnBoard(async (window, hub) =>
    {
        var draft = Vm(hub, "crd_draft");
        await draft.RunPrimaryQuickActionAsync(Token);
        hub.FilterQuery = "chairs";
        hub.SelectCard(Vm(hub, "crd_done_plain"));
        Settle(window);

        Press(window, Face(window, "crd_done_plain"), PhysicalKey.Escape);

        Assert.Equal((true, false), (draft.IsAskingAdvance, hub.HasSelectedCard));
    });

    [Fact]
    public Task While_a_card_asks_only_the_yes_button_is_filled() => OnBoard(async (window, hub) =>
    {
        var draft = Vm(hub, "crd_draft");
        hub.SelectCard(draft);
        Settle(window);
        var (face, panel) = (Face(window, "crd_draft"), window.GetVisualDescendants().OfType<BoardCardDetailPanel>().Single());
        Assert.Equal([Labels.BoardOpenPr], Filled(face), StringComparer.Ordinal);

        await draft.RunPrimaryQuickActionAsync(Token);
        Settle(window);
        Assert.Equal(["Yes, move to Done"], Filled(face), StringComparer.Ordinal);
        Assert.Equal(["Yes, move to Done"], Filled(panel), StringComparer.Ordinal);

        draft.KeepColumn();
        Settle(window);
        Assert.Equal([Labels.BoardOpenPr], Filled(face), StringComparer.Ordinal);
    });

    [Fact]
    public Task A_step_with_no_answer_says_why_without_a_mouse() => OnBoard((window, _) =>
    {
        string[] names = [.. Face(window, "crd_done_unknown").GetVisualDescendants().OfType<StackPanel>().Where(static p => p.DataContext is BoardLifecycleStage).Select(static p => AutomationProperties.GetName(p) ?? string.Empty)];

        Assert.Equal(["Todo: done", "Agent: not reached", "PR: done", "Merged: Sindri doesn't know if this pull request merged."], names, StringComparer.Ordinal);
        return Task.CompletedTask;
    });

    [Fact]
    public Task The_question_cannot_be_pressed_while_the_card_moves() => OnBoard(async (window, hub) =>
    {
        var draft = Vm(hub, "crd_draft");
        await draft.RunPrimaryQuickActionAsync(Token);
        Settle(window);
        var answered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _server.HoldBoardCall("move-card crd_draft|In Progress", answered.Task);

        var move = draft.MoveTo("In Progress", Token);
        Settle(window);
        Assert.Equal((false, false), (Answer(Face(window, "crd_draft"), "Yes, move to Done").IsEffectivelyEnabled, Answer(Face(window, "crd_draft"), "Keep the card in In Review").IsEffectivelyEnabled));

        answered.SetResult();
        await move;
        Assert.False(draft.IsAskingAdvance);
    });

    private static BoardCardViewModel Vm(BoardHubViewModel hub, string id) => hub.Columns.SelectMany(static c => c.All).Single(c => string.Equals(c.Id, id, StringComparison.Ordinal));

    private static Border Face(Window window, string id) =>
        window.GetVisualDescendants().OfType<Border>().Single(b => b.Classes.Contains("board-card") && b.DataContext is BoardCardViewModel card && string.Equals(card.Id, id, StringComparison.Ordinal));

    private static Button Answer(Control within, string name) =>
        within.GetVisualDescendants().OfType<Button>().Single(b => b.IsEffectivelyVisible && string.Equals(AutomationProperties.GetName(b), name, StringComparison.Ordinal));

    private static string[] Filled(Control within)
    {
        var blue = Assert.IsType<ISolidColorBrush>(within.FindResource("Brush.Primary"), exactMatch: false).Color;
        return [.. within.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible && b.Background is ISolidColorBrush brush && brush.Color == blue).Select(static b => AutomationProperties.GetName(b) ?? string.Empty)];
    }

    private static void Press(Window window, Control control, PhysicalKey key)
    {
        Assert.True(control.Focus(NavigationMethod.Tab));
        window.KeyPressQwerty(key, RawInputModifiers.None);
        window.KeyReleaseQwerty(key, RawInputModifiers.None);
        Settle(window);
    }

    private static void Settle(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }

    private async Task OnBoard(Func<Window, BoardHubViewModel, Task> body, ComposedBoardView? board = null) =>
        _ = await HeadlessUnitTestSession.GetOrStartForAssembly(typeof(BoardCardAdvanceViewTests).Assembly).Dispatch(async () =>
        {
            _server.SeedBoards(board ?? Served);
            using var hub = new BoardHubViewModel(_server, new Preferences(new InMemoryPreferencesStore()), new FakeLauncher());
            await hub.Refresh(_url, Token);
            var window = new Window { Content = new BoardView { DataContext = hub }, Width = 1500, Height = 1000 };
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
