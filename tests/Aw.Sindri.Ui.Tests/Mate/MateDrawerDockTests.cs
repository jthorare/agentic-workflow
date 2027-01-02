using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Board;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Shell;
using Aw.Sindri.Ui.Views.Shell;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Mate;

/// <summary>The Mate's drawer takes its width from the page, so it covers none of the panels at the window's right edge: board settings, card detail, the detail sheet and the New agent form.</summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class MateDrawerDockTests : IDisposable
{
    private readonly List<Window> _windows = [];
    private readonly CancellationTokenSource _stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
    private readonly InMemoryEndpointRecords _records = new();
    private readonly FakeSindriApi _server = new();
    private readonly FakeTimeProvider _clock = new(A.Noon);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _stop.Dispose();

    private async Task OnShell(double width, Func<ShellWindow, ShellViewModel, Task> body) =>
        _ = await HeadlessUnitTestSession.GetOrStartForAssembly(typeof(MateDrawerDockTests).Assembly).Dispatch(async () =>
        {
            try
            {
                _server.SeedBoards(BoardSamples.Typical);
                _records.Write(A.Record());
                var shell = new ShellViewModel(_records, _server, _clock, new Preferences(new InMemoryPreferencesStore()), new FakeClipboard());
                await shell.Restore(Token);
                var window = new ShellWindow { DataContext = shell, Width = width, Height = 900 };
                _windows.Add(window);
                window.Show();
                _ = shell.Run(_stop.Token);
                await Until(() => shell.State == ShellState.Normal);
                Settle(window);
                await body(window, shell);
            }
            finally
            {
                await _stop.CancelAsync();
                _windows.ForEach(w => w.Close());
                Dispatcher.UIThread.RunJobs();
            }

            return true;
        }, Token);

    private static async Task Until(Func<bool> condition)
    {
        for (var i = 0; i < 200 && !condition(); i++)
        {
            await Task.Delay(10, Token);
            Dispatcher.UIThread.RunJobs();
        }

        Assert.True(condition());
    }

    private static void Settle(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }

    private static Control Shown(Window window, string name) =>
        window.GetVisualDescendants().OfType<Control>().Single(c => string.Equals(c.Name, name, StringComparison.Ordinal) && c.IsEffectivelyVisible);

    private static Rect Box(Window window, string name)
    {
        var control = Shown(window, name);
        return new Rect(control.TranslatePoint(default, window) ?? throw new InvalidOperationException(name), control.Bounds.Size);
    }

    private static void AssertBeside(Window window, string panel)
    {
        var (left, mate) = (Box(window, panel), Box(window, "MateCard"));
        Assert.True(left.Width > 0 && left.Left >= 0 && left.Right <= mate.Left + 0.5, $"{panel} {left} runs under the Mate drawer {mate}");
        Assert.Equal(window.ClientSize.Width, mate.Right, precision: 0);
    }

    private static async Task OpenBoard(ShellWindow window, ShellViewModel shell)
    {
        Assert.True(shell.OpenBoard());
        await Until(() => shell.Board.HasBoard);
        Settle(window);
    }

    [Theory]
    [InlineData(1000)]
    [InlineData(1280)]
    [InlineData(1440)]
    public Task The_drawer_and_the_board_settings_panel_show_side_by_side(double width) => OnShell(width, async (window, shell) =>
    {
        await OpenBoard(window, shell);
        await shell.Board.OpenSettingsAsync(Token);
        Settle(window);
        var alone = Box(window, "BoardSettingsRoot");

        Assert.True(shell.PressMate());
        Settle(window);

        AssertBeside(window, "BoardSettingsRoot");
        AssertBeside(window, "SettingsCloseButton");
        Assert.Equal(alone.Width, Box(window, "BoardSettingsRoot").Width);

        Assert.True(shell.PressMate());
        Settle(window);
        Assert.Equal(alone, Box(window, "BoardSettingsRoot"));
    });

    [Theory]
    [InlineData(1000)]
    [InlineData(1440)]
    public Task The_settings_panel_opened_over_the_open_drawer_shows_beside_it(double width) => OnShell(width, async (window, shell) =>
    {
        await OpenBoard(window, shell);
        Assert.True(shell.PressMate());
        Settle(window);

        await shell.Board.OpenSettingsAsync(Token);
        Settle(window);

        AssertBeside(window, "BoardSettingsRoot");
    });

    [Theory]
    [InlineData(1000)]
    [InlineData(1440)]
    public Task The_card_detail_panel_shows_beside_the_drawer(double width) => OnShell(width, async (window, shell) =>
    {
        await OpenBoard(window, shell);
        shell.Board.SelectCard(shell.Board.Columns[0].Cards[0]);
        Assert.True(shell.PressMate());
        Settle(window);

        AssertBeside(window, "BoardCardDetail");
    });

    // 1440 less the drawer is under Size.SheetCoversBelow: the sheet covers what is left of the page, as in a narrow window, and goes back beside it when the drawer closes.
    [Theory]
    [InlineData(1000, true)]
    [InlineData(1440, false)]
    [InlineData(1900, false)]
    public Task The_detail_sheet_shows_beside_the_drawer(double width, bool coversAlone) => OnShell(width, (window, shell) =>
    {
        Assert.True(DeepLink.TryParse("decision/DEC-7", out var link));
        shell.Navigate(link);
        Settle(window);
        var sheet = Shown(window, "Sheet");
        Assert.Equal(coversAlone, sheet.Classes.Contains("covers"));

        Assert.True(shell.PressMate());
        Settle(window);

        AssertBeside(window, "Sheet");
        Assert.Equal(width < 1660, sheet.Classes.Contains("covers"));
        Assert.Equal(width >= 1660, Shown(window, "Page").IsEnabled);

        Assert.True(shell.PressMate());
        Settle(window);
        Assert.Equal(coversAlone, sheet.Classes.Contains("covers"));
        return Task.CompletedTask;
    });

    [Fact]
    public Task The_New_agent_form_shows_beside_the_drawer() => OnShell(1000, (window, shell) =>
    {
        shell.NewAgent.Open();
        Assert.True(shell.PressMate());
        Settle(window);

        AssertBeside(window, "NewAgentSheet");
        return Task.CompletedTask;
    });

    [Theory]
    [InlineData(1000, 420)]
    [InlineData(1100, 520)]
    [InlineData(1280, 560)]
    public Task The_drawer_gives_up_width_in_a_narrow_window_and_leaves_the_top_bar_whole(double width, double drawer) => OnShell(width, (window, shell) =>
    {
        var bar = Box(window, "TopBar");

        Assert.True(shell.PressMate());
        Settle(window);

        Assert.Equal(drawer, Box(window, "MateCard").Width);
        Assert.Equal(bar, Box(window, "TopBar"));
        Assert.Equal(bar.Bottom, Box(window, "MateCard").Top);
        AssertBeside(window, "Page");
        return Task.CompletedTask;
    });

    [Fact]
    public Task Resizing_the_window_with_the_drawer_open_keeps_the_settings_panel_beside_it() => OnShell(1440, async (window, shell) =>
    {
        await OpenBoard(window, shell);
        await shell.Board.OpenSettingsAsync(Token);
        Assert.True(shell.PressMate());
        Settle(window);

        window.Width = 1000;
        Settle(window);

        AssertBeside(window, "BoardSettingsRoot");
        Assert.Equal(420, Box(window, "MateCard").Width);
    });

    [Fact]
    public Task Focus_goes_into_the_drawer_and_back_to_what_had_it() => OnShell(1440, async (window, shell) =>
    {
        await OpenBoard(window, shell);
        await shell.Board.OpenSettingsAsync(Token);
        Settle(window);
        var close = Shown(window, "SettingsCloseButton");
        Assert.True(close.Focus(NavigationMethod.Tab));

        Assert.True(shell.PressMate());
        await Until(() => !shell.Mate.IsBusy);
        Settle(window);
        Assert.True(window.FocusManager?.GetFocusedElement() is Visual inside && Shown(window, "MateCard").IsVisualAncestorOf(inside));

        Assert.True(shell.PressMate());
        Settle(window);
        Assert.Same(close, window.FocusManager?.GetFocusedElement());
    });
}
