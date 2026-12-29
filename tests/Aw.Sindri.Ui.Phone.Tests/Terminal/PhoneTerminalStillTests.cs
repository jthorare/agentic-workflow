using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.Phone.Layout;
using Aw.Sindri.Ui.Phone.Sindri;
using Aw.Sindri.Ui.Phone.Terminal;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.Theme;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Tests.Views;

namespace Aw.Sindri.Ui.Phone.Tests.Terminal;

/// <summary>Nothing a finger aims at moves while a terminal connects, loses its connection or gets it back (issue 6870).</summary>
[Trait("Lane", "unit")]
public sealed class PhoneTerminalStillTests
{
    private readonly FakeTerminals _terminals = new();

    // 361 and 381 are the closed phone, 433 is one of the two panes of the open one
    [Theory]
    [InlineData(361, 1.0)]
    [InlineData(381, 1.5)]
    [InlineData(433, 1.0)]
    public Task The_buttons_stay_where_they_are_from_connecting_to_live(int width, double text) => OnUi(text, async () =>
    {
        var link = _terminals.Add();
        using var terminal = Terminal();
        var window = Show(terminal.View, width);
        var before = Place(window, "Type");

        link.Say(FakeTerminals.Frame);
        await Until(() => !Says(window, "Connecting…"));

        Assert.Equal(before, Place(window, "Type"));
        window.Close();
    });

    // the screens put "Type" and "Fit to phone" on the name's row; the words are then over the terminal and take no line of it
    [Theory]
    [InlineData(381, 1.0)]
    [InlineData(381, 1.5)]
    [InlineData(866, 1.0)]
    public Task The_terminal_and_its_keys_keep_their_place_when_the_connection_goes_and_comes(int width, double text) => OnUi(text, async () =>
    {
        var first = _terminals.Add();
        _terminals.AddNothing();
        using var terminal = Terminal();
        _ = terminal.TakeTools();
        var window = Show(terminal.View, width);
        var before = (Screen(window), Place(window, "Esc"));
        Assert.True(Says(window, "Connecting…"));
        FrameFile.Save(window, Name("connecting", width, text));

        first.Say(FakeTerminals.Frame);
        await Until(() => !Says(window, "Connecting…"));
        Assert.Equal(before, (Screen(window), Place(window, "Esc")));
        FrameFile.Save(window, Name("live", width, text));

        first.Break();
        await Until(() => window.GetVisualDescendants().OfType<TextBlock>().Any(static t => t is { IsEffectivelyVisible: true, Text.Length: > 20 }));
        Assert.Equal(before, (Screen(window), Place(window, "Esc")));
        FrameFile.Save(window, Name("lost", width, text));
        window.Close();
    });

    [Theory]
    [InlineData(1)]
    [InlineData(1.5)]
    public Task Why_it_ended_is_read_in_full_over_the_terminal(double text) => OnUi(text, async () =>
    {
        _ = _terminals.Add(closeCode: 4999);
        using var terminal = Terminal();
        _ = terminal.TakeTools();
        var window = Show(terminal.View, 381);
        await Until(() => !Says(window, "Connecting…"));
        FrameFile.Save(window, Name("ended", 381, text));

        var words = window.GetVisualDescendants().OfType<TextBlock>().First(static t => t is { IsEffectivelyVisible: true, Text.Length: > 20 });
        Assert.True(words.TextLayout.Height <= words.Bounds.Height + 0.5 && words.TextLayout.Width <= words.Bounds.Width + 0.5, $"'{words.Text}' is cut");
        Assert.InRange(words.TranslatePoint(new Point(0, words.Bounds.Height), window)!.Value.Y, 0, Screen(window).Bottom);
        var retry = window.GetVisualDescendants().OfType<Button>().Single(static b => b.IsEffectivelyVisible && string.Equals(b.Content as string, "Try again", StringComparison.Ordinal));
        Assert.True(retry.Bounds.Height >= 44);
        window.Close();
    });

    private static string Name(string state, int width, double text) =>
        string.Create(CultureInfo.InvariantCulture, $"layout-terminal-{state}-{width}-{(text > 1 ? "large" : "normal")}");

    private static Rect Screen(Window window)
    {
        var screen = window.GetVisualDescendants().OfType<ScrollViewer>().First(static s => s is { IsEffectivelyVisible: true, Content: Panel } and not KeyRow);
        return new Rect(screen.TranslatePoint(default, window)!.Value, screen.Bounds.Size);
    }

    private static Point Place(Window window, string name) => window.GetVisualDescendants().OfType<Button>()
        .Single(b => b.IsEffectivelyVisible && string.Equals(Avalonia.Automation.AutomationProperties.GetName(b), name, StringComparison.Ordinal))
        .TranslatePoint(default, window)!.Value;

    private static bool Says(Window window, string words) =>
        window.GetVisualDescendants().OfType<TextBlock>().Any(t => t.IsEffectivelyVisible && string.Equals(t.Text, words, StringComparison.Ordinal));

    private static async Task Until(Func<bool> done)
    {
        for (var i = 0; i < 500 && !done(); i++)
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(2, TestContext.Current.CancellationToken);
        }

        Dispatcher.UIThread.RunJobs();
        Assert.True(done(), "the terminal never got there");
    }

    private static Window Show(Control view, int width)
    {
        var window = new Window { Width = width, Height = 600, Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    private PhoneTerminal Terminal() => new(_terminals, static () => RemoteSindri.Address(5000), new WallTarget("claude-code", "s1"));

    private static Task<bool> OnUi(double text, Func<Task> body) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(PhoneTerminalStillTests).Assembly).Dispatch(
        async () =>
        {
            PhoneTextScale.Apply(Application.Current!.Resources, text);
            try
            {
                await body();
            }
            finally
            {
                PhoneTextScale.Apply(Application.Current!.Resources, 1);
            }

            return true;
        },
        TestContext.Current.CancellationToken);
}
