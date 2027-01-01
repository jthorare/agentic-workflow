using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.Phone.Sindri;
using Aw.Sindri.Ui.Phone.Terminal;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Tests.Terminal;

/// <summary>A link that draws and then breaks, again and again, is not dialled without rest.</summary>
[Trait("Lane", "unit")]
public sealed class TerminalBreakTests
{
    private const string KeepsStopping = "The live view keeps stopping.";

    private readonly FakeTerminals _terminals = new();
    private readonly PauseClock _clock = new();

    private static Task<bool> OnUi(Func<Task> body) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(TerminalBreakTests).Assembly)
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

    private PhoneTerminal Open() => new(_terminals, static () => RemoteSindri.Address(5000), new WallTarget("claude-code", "s1"), _clock);

    private void AddBroken()
    {
        var link = _terminals.Add();
        link.Say(FakeTerminals.Frame);
        link.Close(4999);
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

    // two drawn breaks: the second one is waited out
    private async Task<PhoneTerminal> Waiting()
    {
        AddBroken();
        AddBroken();
        var terminal = Open();
        _ = Show(terminal);
        await Until(() => Words(terminal).Contains(KeepsStopping, StringComparer.Ordinal));
        return terminal;
    }

    [Fact]
    public Task The_wait_says_so_and_Try_again_dials_at_once() => OnUi(async () =>
    {
        using var terminal = await Waiting();
        var next = _terminals.Add();
        Assert.Equal(2, _terminals.Opened.Count);

        Assert.Single(TryAgain(terminal)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Until(() => _terminals.Opened.Count == 3);
        next.Say(FakeTerminals.Frame);
        await Until(() => !TryAgain(terminal).Any());

        Assert.DoesNotContain(KeepsStopping, Words(terminal), StringComparer.Ordinal);
        _clock.Advance(TimeSpan.FromSeconds(1));
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(3, _terminals.Opened.Count);
    });

    [Fact]
    public Task The_words_go_when_the_wait_ends_in_a_picture() => OnUi(async () =>
    {
        using var terminal = await Waiting();
        var next = _terminals.Add();
        next.Say(FakeTerminals.Frame);

        _clock.Advance(TimeSpan.FromSeconds(1));
        await Until(() => !TryAgain(terminal).Any());

        Assert.DoesNotContain(KeepsStopping, Words(terminal), StringComparer.Ordinal);
    });

    [Fact]
    public Task Closing_the_view_ends_the_wait() => OnUi(async () =>
    {
        var terminal = await Waiting();

        terminal.Dispose();
        await Until(() => terminal.Streaming.IsCompleted);
        _clock.Advance(TimeSpan.FromMinutes(1));
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(2, _terminals.Opened.Count);
    });

    // why: the links are few, so a terminal that dials without rest runs out of them and this test still ends
    [Fact]
    public Task A_link_that_breaks_after_every_picture_is_dialled_with_a_growing_pause() => OnUi(async () =>
    {
        for (var i = 0; i < 6; i++)
        {
            AddBroken();
        }

        using var terminal = Open();
        var dials = 2;   // the first break is dialled at once
        foreach (var pause in (int[])[1, 2, 4])
        {
            await Until(() => _terminals.Opened.Count >= dials);
            await Until(() => _clock.Pauses.Contains(TimeSpan.FromSeconds(pause)));
            Assert.Equal(dials, _terminals.Opened.Count);
            _clock.Advance(TimeSpan.FromSeconds(pause) - TimeSpan.FromMilliseconds(1));
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(dials, _terminals.Opened.Count);
            _clock.Advance(TimeSpan.FromMilliseconds(1));
            dials++;
        }

        await Until(() => _terminals.Opened.Count == dials);
    });

    [Fact]
    public Task A_link_that_held_for_a_while_is_dialled_at_once_again() => OnUi(async () =>
    {
        AddBroken();
        var held = _terminals.Add();
        _ = _terminals.Add();
        using var terminal = Open();
        var window = Show(terminal);
        Assert.DoesNotContain(KeepsStopping, Words(terminal), StringComparer.Ordinal);   // the first break says nothing of it
        held.Say(FakeTerminals.Frame);
        held.Say("""{"t":"ping"}""");
        await Until(() => _terminals.Sent.Count == 1);
        _clock.Advance(TimeSpan.FromSeconds(15));
        held.Say("""{"t":"ping"}""");
        await Until(() => _terminals.Sent.Count == 2);
        _clock.Advance(TimeSpan.FromSeconds(15));

        held.Close(4999);
        await Until(() => _terminals.Opened.Count == 3);
        window.Close();
    });
}
