using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.Phone.Sindri;
using Aw.Sindri.Ui.Phone.Terminal;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Tests.Terminal;

/// <summary>"Fit to phone" outlives the terminal it was tapped in: a lost link, a tab change, a sheet or a locked phone makes a new one.</summary>
[Trait("Lane", "unit")]
public sealed class FitChoiceTests
{
    private const string Picture = """{"t":"frame","seq":1,"rows":["line"],"cursor":{"x":0,"y":0},"w":80,"h":1,"inMode":0,"alt":0,"dead":0}""";

    private readonly FakeTerminals _terminals = new();
    private readonly FitChoices _fits = new();

    [Fact]
    public Task The_next_terminal_of_the_session_asks_for_the_phone_s_size_once() => OnUi(async () =>
    {
        var size = await LeftOn();

        var link = _terminals.Add();
        using var terminal = Open();
        var window = await Live(terminal, link);
        await Until(() => _terminals.Sent.Count == 2);
        link.Say(Picture);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal([size, size], _terminals.Sent, StringComparer.Ordinal);
        Assert.True(Fit(terminal).IsChecked);
        window.Close();
    });

    [Theory]
    [InlineData("studio", "s2")]
    [InlineData("laptop", "s1")]
    public Task Another_session_or_computer_starts_off(string computer, string session) => OnUi(async () =>
    {
        _ = await LeftOn();

        await AssertStartsOff(computer, session);
    });

    [Fact]
    public Task Turned_off_it_stays_off_in_the_next_terminal() => OnUi(async () =>
    {
        var link = _terminals.Add();
        _ = _terminals.Add();
        using (var terminal = Open())
        {
            var window = await Live(terminal, link);
            Tap(terminal);
            Tap(terminal);
            window.Close();
        }

        await AssertStartsOff("studio", "s1");
    });

    [Theory]
    [InlineData("""{"t":"ready","readOnly":true}""")]
    [InlineData("""{"t":"ready","resizable":false}""")]
    public Task A_session_that_takes_no_size_is_off_from_then_on(string ready) => OnUi(async () =>
    {
        _ = await LeftOn();
        var link = _terminals.Add();
        using (var terminal = Open())
        {
            link.Say(ready);
            var window = Show(terminal);
            link.Say(Picture);
            await Until(() => Fit(terminal).IsChecked == false);
            window.Close();
        }

        await AssertStartsOff("studio", "s1");
    });

    [Fact]
    public Task A_session_that_ended_is_forgotten() => OnUi(async () =>
    {
        _ = await LeftOn();
        var link = _terminals.Add();
        using (var terminal = Open())
        {
            var window = await Live(terminal, link);
            link.Close(4016);
            await Until(() => terminal.Streaming.IsCompleted);
            window.Close();
        }

        Assert.False(_fits.IsOn("studio", new WallTarget("claude-code", "s1")));
    });

    private static Task<bool> OnUi(Func<Task> body) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(FitChoiceTests).Assembly).Dispatch(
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

    private static async Task<Window> Live(PhoneTerminal terminal, FakeTerminals.FakeLink link)
    {
        var window = Show(terminal);
        link.Say(Picture);
        await Until(() => Fit(terminal).IsEffectivelyEnabled);
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    private static ToggleButton Fit(PhoneTerminal terminal) =>
        terminal.View.GetVisualDescendants().OfType<ToggleButton>().Single(static b => SpokenNames.Says(b, "Fit to phone"));

    private static void Tap(PhoneTerminal terminal)
    {
        var button = Fit(terminal);
        button.IsChecked = button.IsChecked != true;
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
    }

    private PhoneTerminal Open(string computer = "studio", string session = "s1") =>
        new(_terminals, static () => RemoteSindri.Address(5000), new WallTarget("claude-code", session)) { Remembered = (_fits, computer) };

    // A terminal where "Fit to phone" was tapped, closed again as a tab change closes it. Gives back the size it asked for.
    private async Task<string> LeftOn()
    {
        var link = _terminals.Add();
        using var terminal = Open();
        var window = await Live(terminal, link);
        Tap(terminal);
        window.Close();
        return Assert.Single(_terminals.Sent);
    }

    private async Task AssertStartsOff(string computer, string session)
    {
        var sent = _terminals.Sent.Count;
        var link = _terminals.Add();
        using var terminal = Open(computer, session);
        var window = await Live(terminal, link);

        Assert.False(Fit(terminal).IsChecked);
        Assert.Equal(sent, _terminals.Sent.Count);
        window.Close();
    }
}
