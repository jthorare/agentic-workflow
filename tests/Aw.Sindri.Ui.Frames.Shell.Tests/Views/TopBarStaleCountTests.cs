using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Shell;
using Aw.Sindri.Ui.Views.Shell;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Frames.Shell.Tests.Views;

/// <summary>The Agents tab count in the top bar (#4001): its automation peer announces stale and its tooltip stays enabled when the navigation is disabled.</summary>
[Lane(TestLane.Integration)]
public sealed class TopBarStaleCountTests : IDisposable
{
    private readonly List<Window> _windows = [];
    private readonly CancellationTokenSource _stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
    private readonly InMemoryEndpointRecords _records = new();
    private readonly FakeSindriApi _server = new();
    private readonly FakeTimeProvider _clock = new(A.Noon);
    private readonly InMemoryPreferencesStore _preferences = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _stop.Dispose();

    private async Task OnUi(Func<Task> body) =>
        _ = await HeadlessUnitTestSession.GetOrStartForAssembly(typeof(TopBarStaleCountTests).Assembly)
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

    private static void Settle(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }

    private async Task<(ShellWindow Window, ShellViewModel Shell)> ConnectedWithAgents(int live)
    {
        _records.Write(A.Record());
        _server.Current = A.Status() with { Sessions = new SessionCountsView(Live: live, Asking: 1, Problems: 0) };
        var shell = new ShellViewModel(_records, _server, _clock, new Preferences(_preferences), new FakeClipboard());
        await shell.Restore(Token);
        var window = new ShellWindow { DataContext = shell };
        _windows.Add(window);
        window.Show();
        _ = shell.Run(_stop.Token);
        for (var i = 0; i < 400 && (shell.State != ShellState.Normal || shell.Agents.NavCount.Length == 0); i++)
        {
            await Task.Delay(10, Token);
            Dispatcher.UIThread.RunJobs();
        }

        Assert.Equal(ShellState.Normal, shell.State);
        Settle(window);
        return (window, shell);
    }

    private async Task AdvanceUntil(Window window, Func<bool> condition)
    {
        for (var i = 0; i < 400 && !condition(); i++)
        {
            _clock.Advance(HealthViewModel.RetryEvery);
            await Task.Delay(10, Token);
            Dispatcher.UIThread.RunJobs();
        }

        Assert.True(condition(), "the shell never reached the state");
        Settle(window);
    }

    private static Control AgentsCount(Window window) =>
        window.GetVisualDescendants().OfType<Control>()
            .Single(c => string.Equals(AutomationProperties.GetAutomationId(c), "NavCount.Agents", StringComparison.Ordinal));

    [Fact]
    public Task Agents_count_wrapper_announces_stale_through_its_peer_and_keeps_its_tooltip_when_disabled() => OnUi(async () =>
    {
        var (window, shell) = await ConnectedWithAgents(live: 3);
        var wrapper = Assert.IsType<Border>(AgentsCount(window));
        var peer = ControlAutomationPeer.CreatePeerForElement(wrapper);
        var inner = wrapper.GetVisualDescendants().OfType<TextBlock>().Single();
        Assert.True(peer.IsControlElement());
        Assert.Equal(AutomationControlType.Text, peer.GetAutomationControlType());
        Assert.False(ControlAutomationPeer.CreatePeerForElement(inner).IsControlElement());
        Assert.Equal("3", peer.GetName());
        Assert.True(ToolTip.GetShowOnDisabled(wrapper));
        Assert.Null(ToolTip.GetTip(wrapper));

        _records.Remove();
        await AdvanceUntil(window, () => shell.State == ShellState.NotRunning);

        var nav = window.GetVisualDescendants().OfType<StackPanel>().Single(p => string.Equals(p.Name, "NavigationGroup", StringComparison.Ordinal));
        Assert.False(nav.IsEffectivelyEnabled);
        Assert.True(ToolTip.GetShowOnDisabled(wrapper));
        Assert.Equal(Labels.StaleCountTip, ToolTip.GetTip(wrapper));
        Assert.Equal(Labels.StaleCount("3"), ControlAutomationPeer.CreatePeerForElement(wrapper).GetName());

        _records.Write(A.Record());
        await AdvanceUntil(window, () => shell.State == ShellState.Normal);

        Assert.Equal("3", ControlAutomationPeer.CreatePeerForElement(wrapper).GetName());
        Assert.Null(ToolTip.GetTip(wrapper));
    });
}
