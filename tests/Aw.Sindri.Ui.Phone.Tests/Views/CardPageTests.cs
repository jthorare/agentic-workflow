using System.Text.Json;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.RemoteLink.Core;
using Aw.RemoteLink.Testing;
using Aw.Sindri.Ui.Phone.Sindri;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.Theme;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Phone.Views;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>A tap on a card opens it: over the list on the closed phone, beside it on the open one.</summary>
[Trait("Lane", "integration")]
public sealed class CardPageTests : IDisposable
{
    private const double Closed = 381;
    private const double Upright = 585;
    private const double Open = 866;
    private const string Row = """{"id":"brd_1","name":"Sprint","columns":["To Do","In Progress"],"autoMove":false}""";
    private const string Cards = """{"card":{"id":"card_1","column":"In Progress","title":"First","version":1}},{"card":{"id":"card_2","column":"In Progress","title":"Second","version":1}}""";

    private readonly CannedSindri _sindri = new();
    private readonly HttpClient _http;
    private readonly BoardsViewModel _tab;

    public CardPageTests()
    {
        _http = new HttpClient(_sindri);
        var clock = new FakeTimeProvider(KnownInstants.Epoch);
        _tab = new BoardsViewModel(RemoteSindri.Client(_http, new InMemoryLinkSecrets(new FakeStepGate()), ComputerId.Create("studio").Value, clock), static () => RemoteSindri.Address(5000), doors: null, clock);
        _sindri.On("GET /sindri/boards", $$"""{"boards":[{{Row}}]}""");
        _sindri.On("GET /sindri/boards/brd_1", $$$"""{"boards":null,"board":{"board":{{{Row}}},"cards":[{{{Cards}}}],"prOnly":[],"leftBehind":0}}""");
        foreach (var card in (string[])["card_1", "card_2"])
        {
            _sindri.On("GET /sindri/board-cards/" + card, """{"card":{"version":1},"replies":[],"reply":{"availability":"ready","route":"terminal","target":"t1","lastMessage":"What next?"}}""");
        }
    }

    public void Dispose() => _http.Dispose();

    [Theory]
    [InlineData(Closed)]
    [InlineData(Upright)]
    public Task A_tap_opens_the_card_over_the_list_and_back_shows_the_list_again(double width) => OnUi(async () =>
    {
        var window = await Show(width);
        Assert.Equal(2, Rows(window).Count);
        Assert.Empty(Shown<CardView>(window));

        Tap(Rows(window)[1]);
        await _tab.Reading;
        Dispatcher.UIThread.RunJobs();

        Assert.Empty(Rows(window));
        Assert.Equal("Second", Assert.IsType<PhoneBoardCard>(Assert.Single(Shown<CardView>(window)).DataContext).Title);
        Assert.Contains("What next?", Shown<TextBlock>(window).Select(static t => t.Text), StringComparer.Ordinal);

        Tap(Button(window, "Back to In Progress"));
        Assert.Equal(2, Rows(window).Count);
        Assert.Empty(Shown<CardView>(window));
        window.Close();
    });

    [Fact]
    public Task Folding_and_opening_keeps_the_card_and_what_is_typed_on_it() => OnUi(async () =>
    {
        var window = await Show(Closed);
        Tap(Rows(window)[1]);
        await _tab.Reading;
        Dispatcher.UIThread.RunJobs();
        Assert.Single(Shown<TextBox>(window)).Text = "Half a thou";

        foreach (var (width, rows) in ((double, int)[])[(Open, 2), (Closed, 0), (Upright, 0), (Open, 2)])
        {
            window.Width = width;
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(rows, Rows(window).Count);
            Assert.Equal("Half a thou", Assert.Single(Shown<TextBox>(window)).Text);
            Assert.Equal(rows == 0, Shown<Button>(window).Exists(static b => string.Equals(b.Content as string, "Back to In Progress", StringComparison.Ordinal)));
        }

        window.Close();
    });

    [Fact]
    public Task Send_is_off_until_something_is_typed_and_stands_beside_the_box() => OnUi(async () =>
    {
        var window = await Show(Closed);
        Tap(Rows(window)[0]);
        await _tab.Reading;
        Dispatcher.UIThread.RunJobs();
        var (box, send) = (Assert.Single(Shown<TextBox>(window)), Button(window, "Send"));

        Assert.False(send.IsEffectivelyEnabled);
        box.Text = "Ship it";
        Dispatcher.UIThread.RunJobs();

        Assert.True(send.IsEffectivelyEnabled);
        Assert.InRange(send.TranslatePoint(default, window)!.Value.Y, box.TranslatePoint(default, window)!.Value.Y - 1, box.TranslatePoint(default, window)!.Value.Y + box.Bounds.Height);
        window.Close();
    });

    [Fact]
    public Task Release_asks_first_and_not_yet_takes_it_back() => OnUi(async () =>
    {
        _sindri.On("GET /sindri/board-cards/card_1", """{"card":{"version":1},"replies":[],"reply":{"availability":"uncertain","pendingReplyId":"6f1c1e0e-0000-4000-8000-000000000001"}}""");
        var window = await Show(Closed);
        Tap(Rows(window)[0]);
        await _tab.Reading;
        Dispatcher.UIThread.RunJobs();
        Assert.DoesNotContain("Yes, release", Shown<Button>(window).Select(static b => b.Content));

        Tap(Button(window, "Release"));
        _ = Button(window, "Yes, release");
        Assert.DoesNotContain("Release", Shown<Button>(window).Select(static b => b.Content));
        Tap(Button(window, "Not yet"));

        _ = Button(window, "Release");
        Assert.DoesNotContain("Yes, release", Shown<Button>(window).Select(static b => b.Content));
        Assert.DoesNotContain(_sindri.Calls, static c => c.StartsWith("POST", StringComparison.Ordinal));
        window.Close();
    });

    [Theory]
    [InlineData(Closed, 1)]
    [InlineData(Closed, 1.5)]
    [InlineData(Open, 1)]
    [InlineData(Open, 1.5)]
    public Task A_released_text_stands_below_the_box_with_a_button_to_copy_it(double width, double text) => OnUi(async () =>
    {
        const string Typed = "Run every test of the order export again and tell me which of them are still slow today";
        // why: the session's app is PhoneApp, set by TestAppBuilder
        var resources = Application.Current!.Resources;
        PhoneTextScale.Apply(resources, text);
        try
        {
            var window = await Show(width);
            Tap(Rows(window)[0]);
            await _tab.Reading;
            Dispatcher.UIThread.RunJobs();
            _sindri.On("POST /sindri/boards/cards/card_1/reply", """{"replyId":"x","outcome":"queued","note":"Your message is waiting and goes in when the agent takes it."}""");
            var talk = Assert.IsType<PhoneBoardCard>(Assert.Single(Shown<CardView>(window)).DataContext).Talk!;
            talk.Draft = Typed;
            await talk.Send.Run();
            Dispatcher.UIThread.RunJobs();
            var row = Assert.Single(Shown<TextBlock>(window), static t => string.Equals(t.Text, Typed[..80].TrimEnd() + "…", StringComparison.Ordinal));
            Assert.Equal(TextWrapping.Wrap, row.TextWrapping);

            await ReleaseWith(talk, typedNow: "Something else");

            CopiesAndDismisses(window, width, Typed);
            window.Close();
        }
        finally
        {
            PhoneTextScale.Apply(resources, 1);
        }
    });

    [Theory]
    [InlineData(Closed, 1)]
    [InlineData(Closed, 1.5)]
    [InlineData(Open, 1)]
    [InlineData(Open, 1.5)]
    public Task A_waiting_reply_has_a_button_that_takes_it_back(double width, double text) => OnUi(async () =>
    {
        // why: the session's app is PhoneApp, set by TestAppBuilder
        var resources = Application.Current!.Resources;
        PhoneTextScale.Apply(resources, text);
        try
        {
            _sindri.On("GET /sindri/board-cards/card_1", """{"card":{"version":1},"replies":[],"reply":{"availability":"unavailable","waiting":[{"replyId":"a","note":"Waiting.","text":"Rebase on main first","from":"owner"}]}}""");
            _sindri.On("POST /sindri/agents/wake/cancel", """{"requestId":"a","card":"card_1","outcome":"cancelled","text":"Rebase on main first"}""");
            var window = await Show(width);
            Tap(Rows(window)[0]);
            await _tab.Reading;
            Dispatcher.UIThread.RunJobs();
            var button = Button(window, "Take back");
            var at = button.TranslatePoint(default, window)!.Value;
            Assert.True(button.Bounds.Height >= 44);
            Assert.InRange(at.X + button.Bounds.Width, 0, width);
            _ = Assert.Single(Shown<TextBlock>(window), static t => string.Equals(t.Text, CardLabels.FromComputer, StringComparison.Ordinal));

            Tap(button);

            Assert.Contains("POST /sindri/agents/wake/cancel", _sindri.Calls, StringComparer.Ordinal);
            _ = Assert.Single(Shown<TextBlock>(window), static t => string.Equals(t.Text, CardLabels.TookBack, StringComparison.Ordinal));
            _ = Button(window, "Copy it");
            window.Close();
        }
        finally
        {
            PhoneTextScale.Apply(resources, 1);
        }
    });

    private static void CopiesAndDismisses(Window window, double width, string typed)
    {
        foreach (var label in (string[])["Copy it", "Dismiss"])
        {
            var button = Button(window, label);
            Assert.True(button.Bounds.Height >= 44);
            var at = button.TranslatePoint(default, window)!.Value;
            Assert.InRange(at.X, 0, width - button.Bounds.Width);
        }

        Assert.Contains(typed, Shown<TextBlock>(window).Select(static t => t.Text), StringComparer.Ordinal);
        Button(window, "Copy it").RaiseEvent(new RoutedEventArgs(Avalonia.Controls.Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
        var copied = Button(window, "Copied");
        Tap(Button(window, "Dismiss"));
        Assert.False(copied.IsEffectivelyVisible);
        Assert.DoesNotContain(typed, Shown<TextBlock>(window).Select(static t => t.Text), StringComparer.Ordinal);
    }

    // The waiting reply turns uncertain, and a person releases it while another text stands in the box.
    private async Task ReleaseWith(CardTalk talk, string typedNow)
    {
        using var sent = JsonDocument.Parse(_sindri.Sent[0]);
        _sindri.On("GET /sindri/board-cards/card_1", $$$"""{"card":{"version":1},"replies":[],"reply":{"availability":"uncertain","pendingReplyId":"{{{sent.RootElement.GetProperty("replyId").GetString()}}}"}}""");
        _sindri.On("POST /sindri/boards/cards/card_1/reply/release", """{"replyId":"x","outcome":"released"}""");
        talk.Draft = typedNow;
        await talk.Read();
        await talk.AskRelease.Run();
        await talk.Release.Run();
        Dispatcher.UIThread.RunJobs();
    }

    private static List<T> Shown<T>(Window window)
        where T : Control => [.. window.GetVisualDescendants().OfType<T>().Where(static c => c.IsEffectivelyVisible)];

    private static List<Button> Rows(Window window) => [.. Shown<Button>(window).Where(static b => b.Classes.Contains("row"))];

    [Fact]
    public Task Two_waiting_replies_of_the_same_words_have_buttons_of_their_own() => OnUi(async () =>
    {
        _sindri.On("GET /sindri/board-cards/card_1", """{"card":{"version":1},"replies":[],"reply":{"availability":"unavailable","waiting":[{"replyId":"a","note":"Waiting.","text":"Rebase on main first","from":"owner"},{"replyId":"b","note":"Waiting.","text":"Rebase on main first","from":"owner"}]}}""");
        var window = await Show(Closed);
        Tap(Rows(window)[0]);
        await _tab.Reading;
        Dispatcher.UIThread.RunJobs();

        var said = Shown<Button>(window).Where(static b => string.Equals(b.Content as string, "Take back", StringComparison.Ordinal)).Select(static b => AutomationProperties.GetName(b));

        Assert.Equal(["Take back: Rebase on main first, 1", "Take back: Rebase on main first, 2"], said, StringComparer.Ordinal);
        window.Close();
    });

    private static Button Button(Window window, string says) => Assert.Single(Shown<Button>(window), b => string.Equals(b.Content as string, says, StringComparison.Ordinal));

    private static void Tap(Button button)
    {
        button.Command!.Execute(button.CommandParameter);
        Dispatcher.UIThread.RunJobs();
    }

    private async Task<Window> Show(double width)
    {
        await _tab.Load();
        var window = new Window { Width = width, Height = 669, Content = new BoardsView { DataContext = _tab } };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    private static Task<bool> OnUi(Func<Task> body) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(CardPageTests).Assembly).Dispatch(
        async () =>
        {
            await body();
            return true;
        },
        TestContext.Current.CancellationToken);
}
