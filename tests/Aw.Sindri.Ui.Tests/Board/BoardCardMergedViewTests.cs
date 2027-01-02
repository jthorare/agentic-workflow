using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Interactivity;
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

namespace Aw.Sindri.Ui.Tests.Board;

/// <summary>Issue 7012: a merged card in its column and the same card opened offer the same main button.</summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class BoardCardMergedViewTests
{
    private const string Finish = "Move to Done";

    private static readonly Uri _url = new("http://127.0.0.1:7410/");

    private readonly FakeSindriApi _server = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static BoardCardView Merged(bool handsOff, bool ended)
    {
        var card = BoardSamples.Card("crd_1", "To Do", "Rate limit the export", sessions: ended ? 0 : 1, working: 0);
        return card with
        {
            Card = card.Card with { PrimaryPr = "acme/app#42", HandsOff = handsOff, AutoMove = new BoardCardAutoMoveView("off", "Its pull request is merged. Auto-move is off for this board, so this card didn't go to Done.") },
            PrMerged = true,
            AgentEnded = ended,
        };
    }

    [Theory]
    [InlineData(false, false, "merged-card")]
    [InlineData(false, true, "merged-card-ended")]
    [InlineData(true, true, "merged-card-hands-off")]
    public Task The_opened_card_and_its_column_offer_the_same_and_a_second_press_starts_no_agent(bool handsOff, bool ended, string frame) => OnBoard(Merged(handsOff, ended), async (window, hub) =>
    {
        var card = hub.Columns.SelectMany(static c => c.All).Single();
        hub.SelectCard(card);
        await hub.LoadReplies(Token);
        Settle(window);
        FrameFile.Save(window, frame);
        var panel = window.GetVisualDescendants().OfType<BoardCardDetailPanel>().Single();

        Assert.Equal((Finish, Finish), (Offered(Face(window)), Offered(panel)));
        AssertRailIsSecond(panel, ended);

        var button = Primary(Face(window)).Single();
        Assert.True(button.IsEffectivelyEnabled);
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Settle(window);

        Assert.Equal((false, "Done"), (card.IsAskingAdvance, card.Column));
        Assert.Contains("move-card crd_1|Done", _server.BoardCallLog, StringComparer.Ordinal);
        FrameFile.Save(window, frame + "-finished");
        AssertRailIsSecond(panel, ended);

        Primary(Face(window)).Single().RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Settle(window);

        Assert.Equal((false, "Done"), (card.IsStarting, card.Column));
        Assert.Empty(_server.Woken);
        _ = Assert.Single(_server.BoardCallLog, static c => c.StartsWith("move-card", StringComparison.Ordinal));
    });

    [Fact]
    public Task A_merged_card_with_the_agent_list_keeps_move_to_done_as_its_one_filled_button() => OnBoard(Merged(handsOff: false, ended: true), seat: new CardAgentSeatView(
        Occupant: "none", State: "ended", Route: "wake", Choices: [new("claude-code", "Claude Code", Picked: true), new("codex", "Codex")]), body: async (window, hub) =>
    {
        hub.SelectCard(hub.Columns.SelectMany(static c => c.All).Single());
        await hub.LoadReplies(Token);
        Settle(window);
        FrameFile.Save(window, "merged-card-agent-list");
        var panel = window.GetVisualDescendants().OfType<BoardCardDetailPanel>().Single();

        Assert.True(panel.GetVisualDescendants().OfType<ComboBox>().Single(static b => string.Equals(b.Name, "DetailRailAgent", StringComparison.Ordinal)).IsEffectivelyVisible);
        var rail = panel.GetVisualDescendants().OfType<Button>().Single(static b => string.Equals(b.Name, "DetailRailButton", StringComparison.Ordinal));
        Assert.Equal((true, false), (rail.IsEffectivelyVisible, IsFilled(rail)));
        Assert.Equal(Finish, Offered(panel));
        Assert.DoesNotContain(panel.GetVisualDescendants().OfType<Button>(), b => b != Primary(panel).Single() && b.IsEffectivelyVisible && IsFilled(b));
    });

    // the card in its column; a move draws it anew
    private static Border Face(Window window) =>
        window.GetVisualDescendants().OfType<Border>().Single(static b => b.Classes.Contains("board-card") && b.DataContext is BoardCardViewModel);

    // the rail keeps its Resume, never as the filled button
    private static void AssertRailIsSecond(BoardCardDetailPanel panel, bool ended)
    {
        if (ended)
        {
            var rail = panel.GetVisualDescendants().OfType<Button>().Single(static b => string.Equals(b.Name, "DetailRailButton", StringComparison.Ordinal));
            Assert.Equal((true, Labels.RailResume, false), (rail.IsEffectivelyVisible, (string?)rail.Content, IsFilled(rail)));
        }
    }

    private static IEnumerable<Button> Primary(Control within) =>
        within.GetVisualDescendants().OfType<Button>().Where(static b => b.IsEffectivelyVisible && b.Classes.Contains("board-qa-primary"));

    private static string Offered(Control within) => string.Join('|', Primary(within).Select(static b => AutomationProperties.GetName(b)));

    private static bool IsFilled(Button button) =>
        button.Background is ISolidColorBrush brush && brush.Color == Assert.IsType<ISolidColorBrush>(button.FindResource("Brush.Primary"), exactMatch: false).Color;

    private static void Settle(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }

    private async Task OnBoard(BoardCardView card, Func<Window, BoardHubViewModel, Task> body, CardAgentSeatView? seat = null) =>
        _ = await HeadlessUnitTestSession.GetOrStartForAssembly(typeof(BoardCardMergedViewTests).Assembly).Dispatch(async () =>
        {
            var board = BoardSamples.Board([card], [], leftBehind: 0, BoardSamples.Github);
            _server.SeedBoards(board with { Board = board.Board with { Columns = ["To Do", "In Progress", "Done"] } });
            _server.CardReplies = FakeSindriApi.NoAgentRead with { Agent = seat ?? new CardAgentSeatView(State: card.AgentEnded ? "ended" : "working", Resumable: true) };
            using var hub = new BoardHubViewModel(_server, new Preferences(new InMemoryPreferencesStore()), new FakeLauncher());
            await hub.Refresh(_url, Token);
            var window = new Window { Content = new BoardView { DataContext = hub }, Width = 1500, Height = 800 };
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
