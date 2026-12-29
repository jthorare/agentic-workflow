using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.Phone.Sindri;
using Aw.Sindri.Ui.Phone.Terminal;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Phone.Views;

namespace Aw.Sindri.Ui.Phone.Tests.Terminal;

/// <summary>What VoiceOver says by itself of the lines over a terminal.</summary>
[Trait("Lane", "integration")]
public sealed class PhoneTerminalSpokenTests
{
    private const string Ended = "This session ended.";
    private const string NoAnswer = "Your computer didn't answer in time.";
    private readonly FakeTerminals _terminals = new();

    // why: a session that is gone says so as soon as its page opens
    [Fact]
    public Task An_end_that_comes_while_the_page_opens_is_said() => OnUi(async (rig, show) =>
    {
        var link = _terminals.Add();
        var terminal = show();

        link.Close(4016);
        await Until(() => Words(terminal).Contains(Ended, StringComparer.Ordinal));
        rig.Clock.Advance(TimeSpan.FromSeconds(1));
        Dispatcher.UIThread.RunJobs();

        Assert.Equal([(Ended, true)], rig.System.Announced);
    });

    [Fact]
    public Task Connecting_after_a_drop_is_said_once_and_a_picture_says_nothing() => OnUi(async (rig, show) =>
    {
        var link = _terminals.Add();
        _ = _terminals.Add();
        var terminal = show();
        rig.Clock.Advance(TimeSpan.FromSeconds(2));
        link.Say(FakeTerminals.Frame);
        await Until(() => !Words(terminal).Contains("Connecting…", StringComparer.Ordinal));
        link.Say(FakeTerminals.Frame);
        Dispatcher.UIThread.RunJobs();
        Assert.Empty(rig.System.Announced);

        link.Break();
        await Until(() => _terminals.Opened.Count == 2);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal([("Connecting…", false)], rig.System.Announced);
    });

    // why: each try passes through "Connecting…" before it says again why it waits
    [Fact]
    public Task A_try_that_fails_as_the_one_before_says_nothing() => OnUi(async (rig, show) =>
    {
        var first = _terminals.Add();
        var second = _terminals.Add();
        var terminal = show();
        rig.Clock.Advance(TimeSpan.FromSeconds(2));
        first.Close(4017);
        await Until(() => Words(terminal).Contains(NoAnswer, StringComparer.Ordinal));

        rig.Clock.Advance(TimeSpan.FromMinutes(1));
        await Until(() => _terminals.Opened.Count == 2);
        second.Close(4017);
        await Until(() => second.Disposed);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal([(NoAnswer, true)], rig.System.Announced);
    });

    // why: a flapping link says it after every picture that breaks, and must not cut off what the person is hearing
    [Fact]
    public Task Two_breaks_say_that_the_view_keeps_stopping_and_wait_their_turn() => OnUi(async (rig, show) =>
    {
        const string KeepsStopping = "The live view keeps stopping.";
        var first = _terminals.Add();
        var second = _terminals.Add();
        var terminal = show();
        rig.Clock.Advance(TimeSpan.FromSeconds(2));
        first.Say(FakeTerminals.Frame);
        await Until(() => !Words(terminal).Contains("Connecting\u2026", StringComparer.Ordinal));
        first.Break();
        await Until(() => _terminals.Opened.Count == 2);
        Dispatcher.UIThread.RunJobs();
        second.Say(FakeTerminals.Frame);
        await Until(() => !Words(terminal).Contains("Connecting\u2026", StringComparer.Ordinal));
        second.Break();
        await Until(() => Words(terminal).Contains(KeepsStopping, StringComparer.Ordinal));
        Dispatcher.UIThread.RunJobs();

        Assert.Equal([("Connecting\u2026", false), (KeepsStopping, false)], rig.System.Announced);
    });

    [Fact]
    public Task A_key_that_did_not_go_out_is_said() => OnUi(async (rig, show) =>
    {
        var link = _terminals.Add();
        link.Refuses = true;
        var terminal = show();
        rig.Clock.Advance(TimeSpan.FromSeconds(2));
        link.Say(FakeTerminals.Frame);
        var escape = terminal.View.GetVisualDescendants().OfType<Button>().Single(static b => SpokenNames.Says(b, "Esc"));
        await Until(() => escape.IsEffectivelyEnabled);

        escape.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();

        Assert.Equal([("Your last key or paste didn't go out.", true)], rig.System.Announced);
    });

    // The terminal as a page of the app's view, which looks at its marked texts after each layout.
    private Task<bool> OnUi(Func<PhoneRig, Func<PhoneTerminal>, Task> body) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(PhoneTerminalSpokenTests).Assembly)
        .Dispatch(
            async () =>
            {
                var rig = new PhoneRig();
                var view = new PhoneView { DataContext = rig.App };
                var window = new Window { Width = 381, Height = 678, Content = view };
                window.Show();
                PhoneTerminal? shown = null;
                await body(rig, () =>
                {
                    shown = new PhoneTerminal(_terminals, static () => RemoteSindri.Address(5000), new WallTarget("claude-code", "s1"), rig.Clock);
                    view.Slot.Content = new UserControl { Content = shown.View };
                    Dispatcher.UIThread.RunJobs();
                    return shown;
                });
                shown?.Dispose();
                window.Close();
                return true;
            },
            TestContext.Current.CancellationToken);

    private static IEnumerable<string?> Words(PhoneTerminal terminal) => terminal.View.GetVisualDescendants().OfType<TextBlock>().Where(static t => t.IsEffectivelyVisible).Select(static t => t.Text);

    private static async Task Until(Func<bool> there)
    {
        for (var i = 0; !there(); i++)
        {
            Assert.True(i < 1000, "never got there");
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(2, TestContext.Current.CancellationToken);
        }
    }
}
