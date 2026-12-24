using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.Phone.Sindri;
using Aw.Sindri.Ui.Phone.Terminal;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.Theme;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.Views.Controls;

namespace Aw.Sindri.Ui.Phone.Tests.Terminal;

[Trait("Lane", "unit")]
public sealed class PhoneTerminalTests
{
    private static readonly string _wide = """{"t":"frame","seq":1,"rows":[""" + string.Join(',', Enumerable.Repeat('"' + new string('x', 200) + '"', 60))
        + """],"cursor":{"x":0,"y":0},"w":200,"h":60,"inMode":0,"alt":0,"dead":0}""";

    private readonly FakeTerminals _terminals = new();

    private static Task<bool> OnUi(Func<Task> body) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(PhoneTerminalTests).Assembly)
        .Dispatch(
            async () =>
            {
                await body();
                return true;
            },
            TestContext.Current.CancellationToken);

    private PhoneTerminal Open() => new(_terminals, static () => RemoteSindri.Address(5000), new WallTarget("claude-code", "s1"));

    private static async Task Until(Func<bool> there)
    {
        for (var i = 0; !there(); i++)
        {
            Assert.True(i < 1000, "never got there");
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(2, TestContext.Current.CancellationToken);
        }
    }

    private static IEnumerable<string?> Words(PhoneTerminal terminal) => terminal.View.GetVisualDescendants().OfType<TextBlock>().Where(static t => t.IsVisible).Select(static t => t.Text);

    private static Window Show(PhoneTerminal terminal, double width, double height)
    {
        var window = new Window { Width = width, Height = height, Content = terminal.View };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    private static string Screen(int rows, string last) => """{"t":"frame","seq":2,"rows":[""" + string.Concat(Enumerable.Range(1, rows - 1).Select(static i => string.Create(CultureInfo.InvariantCulture, $"\"line {i}\","))) + '"' + last + '"'
        + """],"cursor":{"x":0,"y":""" + (rows - 1).ToString(CultureInfo.InvariantCulture) + """},"w":40,"h":""" + rows.ToString(CultureInfo.InvariantCulture) + ""","inMode":0,"alt":0,"dead":0}""";

    [Fact]
    public Task The_cursor_line_stays_in_view_until_the_person_scrolls_away() => OnUi(async () =>
    {
        var link = _terminals.Add();
        using var terminal = Open();
        var window = Show(terminal, 866, 669);
        var scroll = terminal.View.GetVisualDescendants().OfType<ScrollViewer>().Single(static s => s.FindDescendantOfType<TerminalPaneControl>() is not null);
        link.Say(Screen(3, "first"));
        await Until(() => scroll.Extent.Height > 0);
        link.Say(Screen(60, "newest"));   // the cursor moves below the fold after the first picture
        await Until(() => scroll.Offset.Y > 0 && AtBottom(scroll));

        (window.Width, window.Height) = (381, 400);
        await Until(() => AtBottom(scroll));
        scroll.Offset = new Vector(0, 10);
        Dispatcher.UIThread.RunJobs();
        // The font determines the cell height. Wait for all 80 rows at the same height as the first 60.
        var cellHeight = scroll.Extent.Height / 60;
        link.Say(Screen(80, "newer"));
        await Until(() => scroll.Extent.Height == 80 * cellHeight);

        Assert.Equal(new Vector(0, 10), scroll.Offset);
        window.Close();
    });

    // why: following used to lay out from inside a layout pass, which overflowed the stack as the keyboard came up or the phone folded
    [Fact]
    public Task The_view_changes_size_while_pictures_arrive_and_access_ends() => OnUi(async () =>
    {
        var link = _terminals.Add();
        _ = _terminals.Add(closeCode: 4401);
        using var terminal = Open();
        var window = Show(terminal, 381, 678);
        for (var i = 0; i < 6; i++)
        {
            link.Say(Screen(40 + (i * 5), "newest"));
            (window.Width, window.Height) = i % 2 == 0 ? (866, 400) : (381, 678);
            Dispatcher.UIThread.RunJobs();
        }

        link.Break();
        await Until(() => terminal.Streaming.IsCompleted);
        Dispatcher.UIThread.RunJobs();

        Assert.Contains("This phone's access ended. Pair it again on the computer.", Words(terminal), StringComparer.Ordinal);
        window.Close();
    });

    // why: a Rex block is drawn only as wide and as tall as the hello says; a tmux window ignores it
    [Fact]
    public Task The_hello_asks_for_a_wide_screen() => OnUi(async () =>
    {
        _ = _terminals.Add();
        using var terminal = Open();

        await Until(() => _terminals.Opened.Count == 1);

        Assert.Equal((200, 200), (_terminals.Opened[0].Cols, _terminals.Opened[0].Rows));
    });

    private static bool AtBottom(ScrollViewer scroll) => Math.Abs(scroll.Offset.Y + scroll.Viewport.Height - scroll.Extent.Height) < 1;

    [Theory]
    [InlineData("closed", 381, 678, 1.0)]
    [InlineData("open", 866, 669, 1.0)]
    [InlineData("closed-large", 381, 678, 1.5)]
    [InlineData("open-large", 866, 669, 1.5)]
    public Task A_picture_of_the_live_view_at_the_phones_sizes(string name, int width, int height, double text) => OnUi(async () =>
    {
        // why: the session's app is PhoneApp, set by TestAppBuilder
        PhoneTextScale.Apply(Application.Current!.Resources, text);
        try
        {
            var link = _terminals.Add();
            using var terminal = Open();
            var window = Show(terminal, width, height);
            link.Say(Screen(40, "> waiting for your reply"));
            await Until(() => terminal.View.GetVisualDescendants().OfType<TerminalPaneControl>().Single().Height > 400);
            FrameFile.Save(window, "phone-terminal-" + name);
            window.Close();
        }
        finally
        {
            PhoneTextScale.Apply(Application.Current!.Resources, 1);
        }
    });

    [Fact]
    public Task Opening_the_phone_keeps_the_place_and_sends_the_computer_nothing() => OnUi(async () =>
    {
        var link = _terminals.Add();
        using var terminal = Open();
        var window = Show(terminal, 466, 678);
        link.Say("""{"t":"ping"}""");
        link.Say(_wide);
        var scroll = terminal.View.GetVisualDescendants().OfType<ScrollViewer>().Single(static s => s.FindDescendantOfType<TerminalPaneControl>() is not null);
        await Until(() => scroll.Extent.Width > 1000);
        scroll.Offset = new Vector(120, 40);
        Dispatcher.UIThread.RunJobs();

        (window.Width, window.Height) = (951, 669);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(new Vector(120, 40), scroll.Offset);
        Assert.Equal(["""{"t":"pong"}"""], _terminals.Sent, StringComparer.Ordinal);
        _ = Assert.Single(_terminals.Opened);
        window.Close();
    });

    [Fact]
    public Task A_revoked_phone_is_told_why() => OnUi(async () =>
    {
        var link = _terminals.Add();
        _ = _terminals.Add(closeCode: 4401);
        using var terminal = Open();
        var window = Show(terminal, 466, 678);
        link.Say(FakeTerminals.Frame);
        link.Break();

        await Until(() => terminal.Streaming.IsCompleted);

        Assert.Contains("This phone's access ended. Pair it again on the computer.", Words(terminal), StringComparer.Ordinal);
        window.Close();
    });

    [Fact]
    public Task Disposing_closes_the_socket() => OnUi(async () =>
    {
        var link = _terminals.Add();
        var terminal = Open();
        link.Say(FakeTerminals.Frame);

        terminal.Dispose();
        await Until(() => link.Disposed);
    });
}
