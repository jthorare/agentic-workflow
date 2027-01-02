using System.Diagnostics;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Worktrees;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels.Worktrees;
using Aw.Sindri.Ui.Views.Worktrees;

namespace Aw.Sindri.Ui.Tests.Worktrees;

/// <summary>
/// The Worktrees page with a few hundred trees (issue 7118): only the rows in view are built, and a press on Remove or Remove now counts although the list is read again before the button is let go.
/// The guard counts rows and not time, so a loaded computer does not flake it; the measured times go to the test's output.
/// </summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class WorktreesManyRowsTests : FrameHost
{
    private const int Tracked = 150;
    private const int Untracked = 260;
    private const int Reads = 5;

    private static readonly Uri _url = new("http://127.0.0.1:7410/");
    private static readonly DateTimeOffset _readAt = new(2026, 12, 28, 10, 0, 0, TimeSpan.Zero);

    private readonly FakeSindriApi _server = new();

    // The server reads the trees again between two lists, so each list has a new time on every row.
    private static WorktreeView[] Trees(int read) =>
    [
        .. Enumerable.Range(0, Tracked).Select(i => Wt.Tracked("wt_" + Text(i), "boards/lane-" + Text(i)) with { ReadAt = _readAt.AddMinutes(read) }),
        .. Enumerable.Range(0, Untracked).Select(i => Wt.Orphan("scratch-" + Text(i)) with { ReadAt = _readAt.AddMinutes(read) }),
    ];

    private static string Text(int number) => number.ToString(CultureInfo.InvariantCulture);

    private async Task OnPage(Func<Window, WorktreesPageViewModel, Task> body) => await OnUi(async () =>
    {
        _server.SeedWorktrees(Trees(0));
        var page = new WorktreesPageViewModel(_server);
        await page.Refresh(_url, Token);
        var window = new Window { Width = 1200, Height = 900, Content = new ScrollViewer { Content = new WorktreesPage { DataContext = page } } };
        window.Show();
        try
        {
            Settle(window);
            await body(window, page);
        }
        finally
        {
            window.Close();
        }
    });

    private static List<Border> Frames(Window window) =>
        [.. window.GetVisualDescendants().OfType<Border>().Where(static b => string.Equals(b.Name, "WorktreeFrame", StringComparison.Ordinal))];

    private static Point Middle(Window window, WorktreeRowViewModel row, string button)
    {
        var control = Frames(window).First(f => ReferenceEquals(f.DataContext, row)).GetVisualDescendants().OfType<Button>().First(b => string.Equals(b.Name, button, StringComparison.Ordinal));
        return control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window) ?? throw new InvalidOperationException(button + " is not in the window");
    }

    private async Task PressAcrossARead(Window window, WorktreesPageViewModel page, Point at)
    {
        window.MouseDown(at, MouseButton.Left);
        _server.SeedWorktrees(Trees(1));
        await page.Refresh(_url, Token);
        Settle(window);
        window.MouseUp(at, MouseButton.Left);
        Settle(window);
    }

    [Fact]
    public async Task Only_the_rows_in_view_are_built()
    {
        await OnPage(async (window, page) =>
        {
            var alone = new WorktreesPageViewModel(_server);
            List<double> models = [], shown = [], drawn = [];
            for (var read = 1; read <= Reads; read++)
            {
                _server.SeedWorktrees(Trees(read));
                var timer = Stopwatch.StartNew();
                await alone.Refresh(_url, Token);
                models.Add(timer.Elapsed.TotalMilliseconds);
                timer.Restart();
                await page.Refresh(_url, Token);
                shown.Add(timer.Elapsed.TotalMilliseconds);
                timer.Restart();
                Settle(window);
                drawn.Add(timer.Elapsed.TotalMilliseconds);
            }

            TestContext.Current.TestOutputHelper?.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"one read of {page.Rows.Count} rows, median of {Reads}: view models alone {Median(models):0.0} ms; read into the open page {Median(shown):0.0} ms; layout {Median(drawn):0.0} ms; rows built {Frames(window).Count}"));
            Assert.Equal(Tracked + Untracked, page.Rows.Count);
            Assert.InRange(Frames(window).Count, 5, 60);
        });

        static double Median(List<double> times) => times.Order().ElementAt(times.Count / 2);
    }

    [Fact]
    public Task A_press_on_Remove_counts_when_the_list_is_read_again_before_it_is_let_go() => OnPage(async (window, page) =>
    {
        await PressAcrossARead(window, page, Middle(window, page.Rows[1], "WorktreeRemove"));

        await Until(window, () => page.Rows[1].IsConfirming, "the press on Remove was lost");
    });

    [Fact]
    public Task A_press_on_Remove_now_counts_when_the_list_is_read_again_before_it_is_let_go() => OnPage(async (window, page) =>
    {
        page.Rows[1].AskRemove();
        Settle(window);

        await PressAcrossARead(window, page, Middle(window, page.Rows[1], "WorktreeRemoveConfirm"));

        await Until(window, () => _server.WorktreeCallLog.Contains("remove wt_1", StringComparer.Ordinal), "the press on Remove now was lost");
    });

    [Fact]
    public Task Esc_on_a_question_out_of_view_scrolls_to_that_row_and_focuses_it() => OnPage((window, page) =>
    {
        var row = page.Rows[Tracked - 1];
        row.AskRemove();
        Assert.DoesNotContain(Frames(window), f => ReferenceEquals(f.DataContext, row));

        Assert.True(page.Escape());
        Settle(window);

        var focused = Assert.IsType<Border>(window.FocusManager?.GetFocusedElement());
        Assert.Same(row, focused.DataContext);
        Assert.InRange(focused.TranslatePoint(default, window)?.Y ?? -1, 0, window.Height);
        return Task.CompletedTask;
    });
}
