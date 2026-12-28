using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Board;
using Aw.Sindri.Ui.Views.Board;
using Aw.Sindri.Ui.Views.Reviews;
using Aw.Sindri.Ui.Views.Tour;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Board;

/// <summary>A button that shows "selected" with its border keeps that border under the pointer and while it is pressed (issue 7065).</summary>
[Lane(TestLane.Integration)]
public sealed class SelectedFrameTests
{
    private static readonly Uri _url = new("http://127.0.0.1:7410/");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public Task The_selected_board_keeps_its_frame_under_the_pointer_and_another_board_does_not_get_it() => OnSession(async () =>
    {
        var server = new FakeSindriApi();
        var board = BoardSamples.Board([], [], leftBehind: 0, BoardSamples.Github);
        server.SeedBoards(board, board with { Board = BoardSamples.Row with { Id = "brd_2", Name = "Design" } });
        using var hub = new BoardHubViewModel(server, new Preferences(new InMemoryPreferencesStore()), new FakeLauncher(), clock: new FakeTimeProvider(BoardSamples.Noon));
        await hub.Refresh(_url, Token);

        InWindow(new BoardView { DataContext = hub }, window =>
        {
            var rows = window.GetVisualDescendants().OfType<Button>().Where(static b => b.IsEffectivelyVisible && b.DataContext is BoardChoice && b.Classes.Contains("board-side-item")).ToList();
            Assert.Equal(2, rows.Count);
            KeepsItsFrame(
                window,
                rows.Single(static r => ((BoardChoice)r.DataContext!).IsSelected),
                rows.Single(static r => !((BoardChoice)r.DataContext!).IsSelected),
                "Brush.Clickable.PressedBorder");
        });
    });

    [Theory]
    [InlineData("board-detail-tab", "active", "Brush.Primary")]
    [InlineData("segment", "selected", "Brush.Clickable.PressedBorder")]
    [InlineData("review-board", "selected", "Brush.Primary")]
    [InlineData("tour-dot", "current", "Brush.Primary")]
    public Task Every_other_button_with_a_selected_border_keeps_it_too(string kind, string state, string brush) => OnSession(() =>
    {
        var selected = new Button { Content = "One", Classes = { kind, state } };
        var other = new Button { Content = "Two", Classes = { kind } };
        InWindow(Styled(kind, new StackPanel { Children = { selected, other } }), window => KeepsItsFrame(window, selected, other, brush));
        return Task.CompletedTask;
    });

    // two kinds have their styles in the view they are on, the others in the app's own
    private static Control Styled(string kind, Control content) => kind switch
    {
        "review-board" => new ReviewsPage { Content = content },
        "tour-dot" => new FirstTourOverlay { Content = content },
        _ => content,
    };

    private static void KeepsItsFrame(Window window, Button selected, Button other, string brush)
    {
        Assert.True(window.TryFindResource(brush, window.ActualThemeVariant, out var found));
        var frame = (Color?)((ISolidColorBrush)found!).Color;
        Assert.Equal((false, frame), (selected.IsPointerOver, Border(selected)));

        window.MouseMove(Middle(window, selected));
        Settle(window);
        Assert.Equal((true, frame), (selected.IsPointerOver, Border(selected)));

        Press(window, selected);
        Assert.Equal((true, frame), (selected.IsPressed, Border(selected)));
        LetGoOutside(window);

        window.MouseMove(Middle(window, other));
        Settle(window);
        Assert.True(other.IsPointerOver);
        Assert.NotEqual(frame, Border(other));

        Press(window, other);
        Assert.True(other.IsPressed);
        Assert.NotEqual(frame, Border(other));
        LetGoOutside(window);
    }

    private static Color? Border(Button button) =>
        (button.GetVisualDescendants().OfType<ContentPresenter>().First().BorderBrush as ISolidColorBrush)?.Color;

    private static Point Middle(Window window, Button button) =>
        button.TranslatePoint(new Point(button.Bounds.Width / 2, button.Bounds.Height / 2), window)!.Value;

    private static void Press(Window window, Button button)
    {
        window.MouseDown(Middle(window, button), MouseButton.Left);
        Settle(window);
    }

    // no click: the button that is selected stays the same
    private static void LetGoOutside(Window window)
    {
        var corner = new Point(window.Width - 5, window.Height - 5);
        window.MouseMove(corner);
        window.MouseUp(corner, MouseButton.Left);
        Settle(window);
    }

    private static void InWindow(Control content, Action<Window> body)
    {
        var window = new Window { Content = content, Width = 1400, Height = 800 };
        try
        {
            window.Show();
            Settle(window);
            body(window);
        }
        finally
        {
            window.Close();
            Dispatcher.UIThread.RunJobs();
        }
    }

    private static async Task OnSession(Func<Task> body) =>
        _ = await HeadlessUnitTestSession.GetOrStartForAssembly(typeof(SelectedFrameTests).Assembly).Dispatch(async () =>
        {
            await body();
            return true;
        }, Token);

    private static void Settle(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }
}
