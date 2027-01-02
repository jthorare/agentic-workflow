using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Quota;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Board;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Shell;
using Aw.Sindri.Ui.Views.Shell;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.NeedsYou;

/// <summary>The daily budget's sheet in the window (issue 5696): it takes no keyboard by itself, a press on a chip moves it to Pause, and Esc gives it back.</summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class ExtraUsageSheetViewTests : IDisposable
{
    private static readonly ExtraUsageView _ask = new(
        "one", "claude-code/s1", "Fix login", ExtraUsageView.Asking, 420_000, MaxMicroUsd: null, A.Noon, A.Noon.AddMinutes(5), FallbackLockedBy: null);

    private readonly List<Window> _windows = [];
    private readonly CancellationTokenSource _stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
    private readonly InMemoryEndpointRecords _records = new();
    private readonly FakeSindriApi _server = new();
    private readonly FakeTimeProvider _clock = new(A.Noon);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _stop.Dispose();

    private async Task OnShell(double width, Func<ShellWindow, ShellViewModel, Task> body) =>
        _ = await HeadlessUnitTestSession.GetOrStartForAssembly(typeof(ExtraUsageSheetViewTests).Assembly).Dispatch(async () =>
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

    private static T Named<T>(Window window, string name)
        where T : Control => window.GetVisualDescendants().OfType<T>().Single(c => string.Equals(c.Name, name, StringComparison.Ordinal));

    [Fact]
    public async Task It_appears_without_the_keyboard_and_a_press_on_pause_sends_the_answer() => await OnShell(1200, async (window, shell) =>
    {
        var home = window.FocusManager?.GetFocusedElement();
        _server.ExtraUsageAsks.Add(_ask);

        await shell.ExtraUsage.Refresh(A.Record().Url, Token);
        Settle(window);

        Assert.True(Named<Border>(window, "ExtraUsageSheet").IsEffectivelyVisible);
        Assert.Same(home, window.FocusManager?.GetFocusedElement());
        var pause = Named<Button>(window, "ExtraUsagePause");
        var order = new[] { pause, Named<Button>(window, "ExtraUsageFallback"), Named<Button>(window, "ExtraUsageApprove") };
        Assert.Equal(["Pause", "Switch agent", "Allow one request"], order.Select(AutomationProperties.GetName), StringComparer.Ordinal);
        Assert.Equal(order, window.GetVisualDescendants().OfType<Button>().Where(order.Contains));

        window.MouseDown(Center(pause, window), MouseButton.Left);
        window.MouseUp(Center(pause, window), MouseButton.Left);
        Settle(window);

        Assert.Equal(ExtraUsageDecisionBody.Pause, Assert.Single(_server.ExtraUsageDecisions).Action);
        Assert.False(Named<Border>(window, "ExtraUsageSheet").IsVisible);
    });

    [Fact]
    public async Task Opened_by_a_press_it_focuses_pause_and_escape_returns_the_keyboard() => await OnShell(1200, async (window, shell) =>
    {
        var pill = window.GetVisualDescendants().OfType<Control>().First(static c => string.Equals(c.Name, "HealthPill", StringComparison.Ordinal));
        Assert.True(pill.Focus());
        _server.ExtraUsageAsks.Add(_ask);
        await shell.ExtraUsage.Refresh(A.Record().Url, Token);

        shell.ExtraUsage.Open("one");
        Settle(window);
        Assert.Same(Named<Button>(window, "ExtraUsagePause"), window.FocusManager?.GetFocusedElement());

        window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        Settle(window);

        Assert.False(shell.ExtraUsage.IsShown);
        Assert.Same(pill, window.FocusManager?.GetFocusedElement());
    });

    [Fact]
    public async Task A_keyboard_on_allow_goes_to_pause_when_the_next_agent_shows() => await OnShell(1200, async (window, shell) =>
    {
        _server.ExtraUsageAsks.Add(_ask);
        _server.ExtraUsageAsks.Add(_ask with { LaunchId = "two", Name = "Docs", ExpiresAt = A.Noon.AddMinutes(9) });
        await shell.ExtraUsage.Refresh(A.Record().Url, Token);
        Settle(window);
        Assert.True(Named<Button>(window, "ExtraUsageApprove").Focus());

        _clock.Advance(TimeSpan.FromMinutes(5));
        await Until(() => shell.ExtraUsage.NeedsText.Contains("Docs", StringComparison.Ordinal));

        Assert.Same(Named<Button>(window, "ExtraUsagePause"), window.FocusManager?.GetFocusedElement());
    });

    [Fact]
    public async Task It_waits_behind_the_new_agent_form() => await OnShell(1200, async (window, shell) =>
    {
        shell.NewAgent.Open();
        _server.ExtraUsageAsks.Add(_ask);
        await shell.ExtraUsage.Refresh(A.Record().Url, Token);
        Settle(window);
        Assert.False(Named<Border>(window, "ExtraUsageSheet").IsVisible);

        shell.NewAgent.Close();
        Settle(window);

        Assert.True(Named<Border>(window, "ExtraUsageSheet").IsEffectivelyVisible);
    });

    private static Point Center(Control control, Window window) =>
        control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window) ?? default;
}
