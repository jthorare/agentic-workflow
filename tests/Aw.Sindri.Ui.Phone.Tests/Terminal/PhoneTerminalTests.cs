using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.Phone.LiveWall;
using Aw.Sindri.Ui.Phone.Sindri;
using Aw.Sindri.Ui.Phone.Terminal;
using Aw.Sindri.Ui.Phone.Tests.Support;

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

    [Fact]
    public Task Opening_the_phone_keeps_the_place_and_sends_the_computer_nothing() => OnUi(async () =>
    {
        var link = _terminals.Add();
        using var terminal = Open();
        var window = Show(terminal, 466, 678);
        link.Say("""{"t":"ping"}""");
        link.Say(_wide);
        var scroll = terminal.View.GetVisualDescendants().OfType<ScrollViewer>().Single();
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
