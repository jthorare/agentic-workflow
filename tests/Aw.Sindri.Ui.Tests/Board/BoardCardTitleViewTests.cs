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

/// <summary>Issue 6102: the title box of the card detail panel.</summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class BoardCardTitleViewTests
{
    private const string Title = "Fix the login";

    private static readonly Uri _url = new("http://127.0.0.1:7410/");

    private readonly FakeSindriApi _server = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public Task Enter_sends_the_new_title() => OnPanel(Stored(source: null), (window, box) =>
    {
        Type(window, box, " now");
        Press(window, PhysicalKey.Enter);

        Assert.Equal(box.Text, Assert.Single(_server.DetailSaves).Title);
    });

    [Fact]
    public Task Escape_puts_the_title_back_and_sends_nothing() => OnPanel(Stored(source: null), (window, box) =>
    {
        Type(window, box, " now");
        Press(window, PhysicalKey.Escape);

        Assert.Equal(Title, box.Text);
        Assert.Empty(_server.DetailSaves);
    });

    [Fact]
    public Task A_PR_only_card_shows_no_title_box() =>
        OnPanel(BoardSamples.Board([], [BoardSamples.PrOnly(BoardSamples.Pr(34, "Search filters"), "blk_34")], leftBehind: 0, github: null), (_, box) => Assert.False(box.IsEffectivelyVisible));

    [Fact]
    public Task The_title_of_a_card_from_Linear_is_read_only() => OnPanel(Stored(new CardSourceRefView("linear")), (_, box) => Assert.True(box.IsReadOnly));

    private static ComposedBoardView Stored(CardSourceRefView? source)
    {
        var served = BoardSamples.Card("crd_1", "In Progress", Title);
        return BoardSamples.Board([served with { Card = served.Card with { Source = source } }], [], leftBehind: 0, github: null);
    }

    private static void Type(Window window, TextBox box, string text)
    {
        Assert.True(box.Focus(NavigationMethod.Tab));
        box.CaretIndex = box.Text?.Length ?? 0;
        window.KeyTextInput(text);
        Settle(window);
    }

    private static void Press(Window window, PhysicalKey key)
    {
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

    private async Task OnPanel(ComposedBoardView board, Action<Window, TextBox> body) =>
        _ = await HeadlessUnitTestSession.GetOrStartForAssembly(typeof(BoardCardTitleViewTests).Assembly).Dispatch(async () =>
        {
            _server.SeedBoards(board);
            using var hub = new BoardHubViewModel(_server, new Preferences(new InMemoryPreferencesStore()), new FakeLauncher(), new FakeTerminalConnector());
            await hub.Refresh(_url, Token);
            var window = new Window { Content = new BoardCardDetailPanel { DataContext = hub }, Width = 400, Height = 860 };
            try
            {
                window.Show();
                hub.SelectCard(hub.Columns.SelectMany(static c => c.Cards).Single());
                hub.ShowDetailPropertiesTab();
                Settle(window);
                body(window, window.GetVisualDescendants().OfType<TextBox>().Single(static c => string.Equals(c.Name, "DetailTitleBox", StringComparison.Ordinal)));
            }
            finally
            {
                window.Close();
                Dispatcher.UIThread.RunJobs();
            }

            return true;
        }, Token);
}
