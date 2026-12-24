using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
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

    // In Review: a draft, and a PR with no known state. Done: a draft, a PR with no known state, a merged one with a session, and no PR.
    private static ComposedBoardView Served { get; } = BoardSamples.Board(
        [
            Linked("crd_draft", "In Review", "Rate limit the export", BoardSamples.Pr(41, draft: true)),
            Linked("crd_unknown", "In Review", "Add the audit log"),
            Linked("crd_done_draft", "Done", "Sort the invoices", BoardSamples.Pr(43, draft: true)),
            Linked("crd_done_unknown", "Done", "Tidy the settings page"),
            Linked("crd_done_merged", "Done", "Sign in with email links", sessions: 1) with { Status = new CardStatusView("Merged", "ok", string.Empty, BoardSamples.Noon) },
            BoardSamples.Card("crd_done_plain", "Done", "Order new chairs"),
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
        Press(window, Answer(Face(window, "crd_draft"), "Move to Done"), PhysicalKey.Enter);
        Assert.Equal("Done", draft.Column);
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
        Press(window, Answer(panel, "Move to Done"), PhysicalKey.Enter);
        Assert.Equal("Done", card.Column);
    });

    private static BoardCardViewModel Vm(BoardHubViewModel hub, string id) => hub.Columns.SelectMany(static c => c.All).Single(c => string.Equals(c.Id, id, StringComparison.Ordinal));

    private static Border Face(Window window, string id) =>
        window.GetVisualDescendants().OfType<Border>().Single(b => b.Classes.Contains("board-card") && b.DataContext is BoardCardViewModel card && string.Equals(card.Id, id, StringComparison.Ordinal));

    private static Button Answer(Control within, string name) =>
        within.GetVisualDescendants().OfType<Button>().Single(b => b.IsEffectivelyVisible && string.Equals(AutomationProperties.GetName(b), name, StringComparison.Ordinal));

    private static void Press(Window window, Button button, PhysicalKey key)
    {
        Assert.True(button.Focus(NavigationMethod.Tab));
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

    private static async Task OnBoard(Func<Window, BoardHubViewModel, Task> body) =>
        _ = await HeadlessUnitTestSession.GetOrStartForAssembly(typeof(BoardCardAdvanceViewTests).Assembly).Dispatch(async () =>
        {
            var server = new FakeSindriApi();
            server.SeedBoards(Served);
            using var hub = new BoardHubViewModel(server, new Preferences(new InMemoryPreferencesStore()), new FakeLauncher());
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
