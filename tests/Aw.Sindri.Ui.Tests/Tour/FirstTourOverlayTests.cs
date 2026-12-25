using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Shell;
using Aw.Sindri.Ui.Views.Shell;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Tour;

/// <summary>Headless view tests for the five-step first-run tour overlay (#6111): keyboard stepping, focus trap, and Escape.</summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class FirstTourOverlayTests : IDisposable
{
    private readonly List<Window> _windows = [];
    private readonly CancellationTokenSource _stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
    private readonly InMemoryEndpointRecords _records = new();
    private readonly FakeSindriApi _server = new();
    private readonly FakeTimeProvider _clock = new(A.Noon);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _stop.Dispose();

    private async Task OnUi(Func<Task> body) =>
        _ = await HeadlessUnitTestSession.GetOrStartForAssembly(typeof(FirstTourOverlayTests).Assembly)
            .Dispatch(async () =>
            {
                try
                {
                    await body();
                }
                finally
                {
                    await _stop.CancelAsync();
                    _windows.ForEach(w => w.Close());
                    Dispatcher.UIThread.RunJobs();
                }

                return true;
            }, Token);

    private async Task<(ShellWindow Window, ShellViewModel Shell)> Connected()
    {
        _records.Write(A.Record());
        var shell = new ShellViewModel(_records, _server, _clock, new Preferences(new InMemoryPreferencesStore()), new FakeClipboard());
        await shell.Restore(Token);
        var window = new ShellWindow { DataContext = shell };
        _windows.Add(window);
        window.Show();
        _ = shell.Run(_stop.Token);
        for (var i = 0; i < 200 && shell.State != ShellState.Normal; i++)
        {
            await Task.Delay(10, Token);
            Dispatcher.UIThread.RunJobs();
        }

        Assert.Equal(ShellState.Normal, shell.State);
        Settle(window);
        return (window, shell);
    }

    private static void Settle(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }

    private static T Named<T>(Window window, string name) where T : Control =>
        window.GetVisualDescendants().OfType<T>().First(c => string.Equals(c.Name, name, StringComparison.Ordinal));

    private static bool InsideCard(Window window)
    {
        var card = Named<Control>(window, "TourCard");
        var focused = window.FocusManager?.GetFocusedElement() as Visual;
        return focused is not null && (focused == card || card.IsVisualAncestorOf(focused));
    }

    [Theory]
    [InlineData(Key.M, PhysicalKey.M)]
    [InlineData(Key.N, PhysicalKey.N)]
    public Task The_Mate_and_quick_add_chords_open_nothing_under_the_tour(Key key, PhysicalKey physical) => OnUi(async () =>
    {
        var (window, shell) = await Connected();
        shell.OpenTour();
        Settle(window);
        var command = OperatingSystem.IsMacOS() ? RawInputModifiers.Meta : RawInputModifiers.Control;

        window.KeyPress(key, command | RawInputModifiers.Shift, physical, keySymbol: null);
        Settle(window);

        Assert.Equal((true, false, false), (shell.Tour.IsOpen, shell.Mate.IsOpen, shell.QuickAdd.IsOpen));
    });

    [Fact]
    public Task A_tour_that_starts_over_the_open_Mate_drawer_keeps_focus() => OnUi(async () =>
    {
        var (window, shell) = await Connected();
        Assert.True(shell.PressMate());
        Settle(window);

        shell.OpenTour();
        Settle(window);

        Assert.False(shell.Mate.IsOpen);
        Assert.True(InsideCard(window));
    });

    [Fact]
    public Task Opening_the_tour_shows_step_one_and_keys_walk_all_five_steps_to_Done() => OnUi(async () =>
    {
        var (window, shell) = await Connected();
        shell.OpenTour();
        Settle(window);

        Assert.True(shell.Tour.IsOpen);
        Assert.Equal("Step 1 of 5", Named<TextBlock>(window, "TourStepCounter").Text);
        Assert.False(Named<Button>(window, "TourBackButton").IsVisible);
        Assert.Equal("Next", Named<Button>(window, "TourNextButton").Content);

        window.KeyPress(Key.Right, RawInputModifiers.None, PhysicalKey.ArrowRight, keySymbol: null);
        Settle(window);
        Assert.Equal("Step 2 of 5", Named<TextBlock>(window, "TourStepCounter").Text);
        Assert.True(Named<Button>(window, "TourBackButton").IsVisible);

        window.KeyPress(Key.Left, RawInputModifiers.None, PhysicalKey.ArrowLeft, keySymbol: null);
        Settle(window);
        Assert.Equal("Step 1 of 5", Named<TextBlock>(window, "TourStepCounter").Text);

        window.KeyPress(Key.D5, RawInputModifiers.None, PhysicalKey.Digit5, "5");
        Settle(window);
        Assert.Equal("Step 5 of 5", Named<TextBlock>(window, "TourStepCounter").Text);
        Assert.Equal("Done", Named<Button>(window, "TourNextButton").Content);

        window.KeyPress(Key.Right, RawInputModifiers.None, PhysicalKey.ArrowRight, keySymbol: null);
        Settle(window);
        Assert.False(shell.Tour.IsOpen);
        Assert.NotNull(window.FocusManager?.GetFocusedElement());
    });

    [Fact]
    public Task Escape_closes_the_tour_and_Tab_stays_inside_the_tour_card() => OnUi(async () =>
    {
        var (window, shell) = await Connected();
        shell.OpenTour();
        Settle(window);
        Assert.True(InsideCard(window), "the tour card takes focus when it opens");

        for (var press = 1; press <= 6; press++)
        {
            window.KeyPress(Key.Tab, RawInputModifiers.None, PhysicalKey.Tab, keySymbol: null);
            Settle(window);
            Assert.True(InsideCard(window), string.Create(CultureInfo.InvariantCulture, $"focus left the tour card on Tab press {press}"));
        }

        window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, keySymbol: null);
        Settle(window);
        Assert.False(shell.Tour.IsOpen);
        Assert.True(shell.Tour.HasSeen);
        Assert.NotNull(window.FocusManager?.GetFocusedElement());
    });
}
