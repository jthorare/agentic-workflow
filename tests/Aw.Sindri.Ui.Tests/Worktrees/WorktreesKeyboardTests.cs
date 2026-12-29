using System.Globalization;
using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels.Worktrees;
using Aw.Sindri.Ui.Views.Worktrees;

namespace Aw.Sindri.Ui.Tests.Worktrees;

/// <summary>The keyboard and the screen reader on a long Worktrees page (issue 7118): only the rows near the visible part exist as controls, and neither may notice.</summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed partial class WorktreesKeyboardTests : FrameHost
{
    private const int Trees = 120;
    private const string RowFrame = "WorktreeFrame";
    private const string RemoveButton = "WorktreeRemove";

    private static readonly Uri _url = new("http://127.0.0.1:7410/");

    private readonly FakeSindriApi _server = new();

    private static string Text(int number) => number.ToString(CultureInfo.InvariantCulture);

    private void Seed(int first, int count = Trees) => _server.SeedWorktrees([.. Enumerable.Range(first, count - first).Select(static i => Wt.Tracked("wt_" + Text(i), "boards/lane-" + Text(i)))]);

    private Task OnPage(int width, int height, Func<Window, WorktreesPageViewModel, Task> body) => OnPage(width, height, Trees, static page => page, body);

    private async Task OnPage(int width, int height, int trees, Func<ScrollViewer, Control> host, Func<Window, WorktreesPageViewModel, Task> body) => await OnUi(async () =>
    {
        Seed(0, trees);
        var page = new WorktreesPageViewModel(_server);
        await page.Refresh(_url, Token);
        var window = new Window { Width = width, Height = height, Content = host(new ScrollViewer { Content = new WorktreesPage { DataContext = page } }) };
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

    private static Control? Focused(Window window) => window.FocusManager?.GetFocusedElement() as Control;

    private static int FocusedRow(Window window, WorktreesPageViewModel page) => Focused(window)?.DataContext is WorktreeRowViewModel row ? page.Rows.IndexOf(row) : -1;

    private static void Tab(Window window, bool back)
    {
        window.KeyPress(Key.Tab, back ? RawInputModifiers.Shift : RawInputModifiers.None, PhysicalKey.Tab, keySymbol: null);
        Settle(window);
    }

    private static Control InRow(Window window, int index, string name)
    {
        var rows = Named<ItemsControl>(window, "WorktreeRows");
        rows.ScrollIntoView(index);
        Settle(window);
        return Named<Control>(rows.ContainerFromIndex(index) ?? throw new InvalidOperationException("row " + Text(index) + " is not built"), name);
    }

    // The rows Tab passes, each once, from the focused one until the focus leaves the list.
    private static List<int> Walk(Window window, WorktreesPageViewModel page, bool back)
    {
        List<int> passed = [FocusedRow(window, page)];
        for (var press = 0; press < Trees * 4; press++)
        {
            Tab(window, back);
            var at = FocusedRow(window, page);
            if (at < 0)
            {
                break;
            }

            if (at != passed[^1])
            {
                passed.Add(at);
            }
        }

        return passed;
    }

    // why 896: at that height Tab got stuck with every CacheLength tried, 0.5, 1 and 2 (the most the panel takes), so a higher number can't make this green
    [Theory]
    [InlineData(900, 600)]
    [InlineData(1200, 896)]
    [InlineData(1200, 900)]
    [InlineData(1440, 900)]
    [InlineData(1920, 1400)]
    public Task Tab_and_Shift_Tab_pass_every_row_in_order(int width, int height) => OnPage(width, height, (window, page) =>
    {
        _ = InRow(window, 0, RowFrame).Focus(NavigationMethod.Tab);
        Assert.Equal(Enumerable.Range(0, Trees), Walk(window, page, back: false));

        _ = InRow(window, Trees - 1, RemoveButton).Focus(NavigationMethod.Tab);
        Assert.Equal(Enumerable.Range(0, Trees).Reverse(), Walk(window, page, back: true));
        return Task.CompletedTask;
    });

    [Theory]
    [InlineData(1, RowFrame, false, 1, RemoveButton)]
    [InlineData(1, RemoveButton, false, 2, RowFrame)]
    [InlineData(1, RowFrame, true, 0, RemoveButton)]
    [InlineData(118, RemoveButton, false, 119, RowFrame)]
    [InlineData(118, RowFrame, true, 117, RemoveButton)]
    public Task Tab_goes_on_from_the_focused_row_after_it_was_scrolled_out_of_view(int row, string control, bool back, int nextRow, string nextControl) => OnPage(1200, 900, (window, page) =>
    {
        var scroll = Assert.IsType<ScrollViewer>(window.Content);
        _ = InRow(window, row, control).Focus(NavigationMethod.Tab);
        Settle(window);
        scroll.Offset = new Vector(0, row < Trees / 2 ? scroll.Extent.Height : 0);
        Settle(window);
        Assert.Equal(row, FocusedRow(window, page));

        Tab(window, back);

        Assert.Equal((nextRow, nextControl), (FocusedRow(window, page), Focused(window)?.Name));
        Assert.InRange(Focused(window)?.TranslatePoint(default, window)?.Y ?? -1, 0, window.Height);
        return Task.CompletedTask;
    });

    [Fact]
    public Task A_screen_reader_hears_how_many_worktrees_there_are_and_which_one_this_is() => OnPage(1200, 900, async (window, page) =>
    {
        Assert.Equal("120 worktrees", Spoken(Named<ItemsControl>(window, "WorktreeRows")));
        Assert.EndsWith(", 12 of 120", Spoken(InRow(window, 11, RowFrame)), StringComparison.Ordinal);
        Assert.EndsWith(", 120 of 120", Spoken(InRow(window, 119, RowFrame)), StringComparison.Ordinal);

        Seed(1);
        await page.Refresh(_url, Token);
        Settle(window);

        Assert.Equal("119 worktrees", Spoken(Named<ItemsControl>(window, "WorktreeRows")));
        Assert.EndsWith(", 11 of 119", Spoken(InRow(window, 10, RowFrame)), StringComparison.Ordinal);

        static string Spoken(Control control) => ControlAutomationPeer.CreatePeerForElement(control).GetName();
    });
}
