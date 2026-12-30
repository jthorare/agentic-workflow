using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.Phone.Sindri;
using Aw.Sindri.Ui.Phone.Terminal;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Phone.Tests.Terminal;

/// <summary>Sindri on the computer restarts under an open terminal: the socket breaks, nothing answers for a while, then it answers again.</summary>
[Trait("Lane", "unit")]
public sealed class TerminalRestartTests
{
    private const string NoAnswer = "Your computer didn't answer in time.";

    private readonly FakeTerminals _terminals = new();
    private readonly FakeTimeProvider _clock = new();

    [Fact]
    public Task A_terminal_comes_back_by_itself() => OnUi(async () =>
    {
        var first = _terminals.Add();
        _terminals.AddNothing();
        _terminals.AddNothing();
        var back = _terminals.Add();
        using var terminal = Open();
        var window = Show(terminal);
        first.Say(FakeTerminals.Frame);
        first.Break();
        var dials = 2;

        foreach (var pause in (int[])[1, 2])
        {
            await Until(() => _terminals.Opened.Count == dials && Words(terminal).Contains(NoAnswer, StringComparer.Ordinal));
            Assert.False(terminal.Streaming.IsCompleted);
            _clock.Advance(TimeSpan.FromSeconds(pause));
            dials++;
        }

        back.Say(FakeTerminals.Frame);
        await Until(() => !Words(terminal).Contains(NoAnswer, StringComparer.Ordinal));
        Assert.Equal(4, _terminals.Opened.Count);
        window.Close();
    });

    [Fact]
    public Task Try_again_during_the_restart_goes_on_asking() => OnUi(async () =>
    {
        var first = _terminals.Add();
        _terminals.AddNothing();
        _terminals.AddNothing();
        var back = _terminals.Add();
        using var terminal = Open();
        var window = Show(terminal);
        first.Say(FakeTerminals.Frame);
        first.Break();
        await Until(() => TryAgain(terminal).Any());

        Assert.Single(TryAgain(terminal)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Until(() => _terminals.Opened.Count == 3 && Words(terminal).Contains(NoAnswer, StringComparer.Ordinal));
        Assert.False(terminal.Streaming.IsCompleted);
        _clock.Advance(TimeSpan.FromSeconds(1));
        back.Say(FakeTerminals.Frame);
        await Until(() => !Words(terminal).Contains(NoAnswer, StringComparer.Ordinal));

        Assert.Equal(4, _terminals.Opened.Count);
        window.Close();
    });

    private static Task<bool> OnUi(Func<Task> body) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(TerminalRestartTests).Assembly)
        .Dispatch(
            async () =>
            {
                await body();
                return true;
            },
            TestContext.Current.CancellationToken);

    private static async Task Until(Func<bool> there)
    {
        for (var i = 0; !there(); i++)
        {
            Assert.True(i < 1000, "never got there");
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(2, TestContext.Current.CancellationToken);
        }
    }

    private static Window Show(PhoneTerminal terminal)
    {
        var window = new Window { Width = 381, Height = 678, Content = terminal.View };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    private static IEnumerable<string?> Words(PhoneTerminal terminal) => terminal.View.GetVisualDescendants().OfType<TextBlock>().Where(static t => t.IsVisible).Select(static t => t.Text);

    private static IEnumerable<Button> TryAgain(PhoneTerminal terminal) =>
        terminal.View.GetVisualDescendants().OfType<Button>().Where(static b => b.IsVisible && string.Equals(b.Content as string, "Try again", StringComparison.Ordinal));

    private PhoneTerminal Open() => new(_terminals, static () => RemoteSindri.Address(5000), new WallTarget("claude-code", "s1"), _clock);
}
