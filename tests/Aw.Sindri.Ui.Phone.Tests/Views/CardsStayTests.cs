using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.RemoteLink.Core;
using Aw.RemoteLink.Testing;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Phone.Sindri;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Phone.Views;
using Microsoft.Extensions.Time.Testing;

#pragma warning disable MA0136 // why: the raw strings are JSON, where a line end changes nothing

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>A read that changes nothing on a card leaves it alone on the screen: what a person has open or is typing stays.</summary>
[Trait("Lane", "integration")]
public sealed class CardsStayTests : IDisposable
{
    private const string AsOf = """{"cursor":1,"ledgerHead":1,"projectedAt":null,"rebuilding":false,"stalled":false}""";
    private const string Asked = """
        {"id":"question:nightly@3:12:ask","kind":"question","label":"workflow","subject":null,"item":null,"title":"Ship it?","reason":"a run asks","repo":null,"urgency":"colour",
        "since":"2026-01-01T00:00:00Z","recordedOnly":false,"notice":null,"answerKind":"text","primaryAction":null,"actions":[],"cli":"x"}
        """;

    private const string Row = """{"id":"brd_1","name":"Sprint","columns":["To Do","In Progress"],"autoMove":false}""";

    private readonly CannedSindri _sindri = new();
    private readonly HttpClient _http;
    private readonly SindriApiClient _api;

    public CardsStayTests()
    {
        _http = new HttpClient(_sindri);
        _api = RemoteSindri.Client(_http, new InMemoryLinkSecrets(new FakeStepGate()), ComputerId.Create("studio").Value, new FakeTimeProvider(KnownInstants.Epoch));
        _sindri.On("GET /sindri/decisions", $$"""{"decisions":[],"empty":null,"asOf":{{AsOf}}}""");
        _sindri.On("GET /sindri/boards", $$"""{"boards":[{{Row}}]}""");
    }

    public void Dispose() => _http.Dispose();

    [Fact]
    public Task The_box_being_typed_in_keeps_its_focus_and_cursor_when_another_question_arrives() => OnUi(async () =>
    {
        Waiting(Asked);
        var tab = new NeedsYouViewModel(_api, static () => RemoteSindri.Address(5000), new FakeAppLock(), new FakeTimeProvider(KnownInstants.Epoch));
        await tab.Load();
        var window = Open(new NeedsYouView { DataContext = tab });
        var box = Assert.Single(window.GetVisualDescendants().OfType<TextBox>());
        Assert.True(box.Focus());
        (box.Text, box.CaretIndex) = ("not yet", 3);

        Waiting(Asked.Replace(":12:ask", ":13:ask", StringComparison.Ordinal) + "," + Asked);
        await tab.Load();
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(2, window.GetVisualDescendants().OfType<TextBox>().Count());
        Assert.Contains(box, window.GetVisualDescendants());
        Assert.Equal((true, "not yet", 3), (box.IsFocused, box.Text, box.CaretIndex));
        // The new question waits at the end, so the box being typed in doesn't move. It takes its own place once the typing ends.
        Assert.Equal(["not yet", ""], tab.Cards.Select(static c => c.Reply), StringComparer.Ordinal);
        _ = window.FocusManager.Focus(element: null);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(["", "not yet"], tab.Cards.Select(static c => c.Reply), StringComparer.Ordinal);
        window.Close();
    });

    [Fact]
    public Task The_box_being_typed_in_stays_where_it_is_after_an_answer_that_was_not_taken() => OnUi(async () =>
    {
        Waiting(Asked);
        var tab = new NeedsYouViewModel(_api, static () => RemoteSindri.Address(5000), new FakeAppLock(), new FakeTimeProvider(KnownInstants.Epoch));
        await tab.Load();
        var window = Open(new NeedsYouView { DataContext = tab });
        var box = Assert.Single(window.GetVisualDescendants().OfType<TextBox>());
        Assert.True(box.Focus());
        box.Text = "not yet";
        Waiting(Asked.Replace(":12:ask", ":13:ask", StringComparison.Ordinal) + "," + Asked);

        await Assert.Single(tab.Cards).SendReply!.Run();
        Dispatcher.UIThread.RunJobs();

        Assert.NotNull(tab.Refused.Text);
        Assert.True(box.IsFocused);
        Assert.Equal(["not yet", ""], tab.Cards.Select(static c => c.Reply), StringComparer.Ordinal);
        window.Close();
    });

    [Fact]
    public Task Send_answer_is_off_until_something_is_typed() => OnUi(async () =>
    {
        Waiting(Asked);
        var tab = new NeedsYouViewModel(_api, static () => RemoteSindri.Address(5000), new FakeAppLock(), new FakeTimeProvider(KnownInstants.Epoch));
        await tab.Load();
        var window = Open(new NeedsYouView { DataContext = tab });
        var send = Assert.Single(window.GetVisualDescendants().OfType<Button>(), static b => b.IsEffectivelyVisible && string.Equals(b.Content as string, "Send answer", StringComparison.Ordinal));
        var box = Assert.Single(window.GetVisualDescendants().OfType<TextBox>());

        Assert.False(send.IsEffectivelyEnabled);
        box.Text = "  ";
        Assert.False(send.IsEffectivelyEnabled);
        box.Text = "yes";
        Assert.True(send.IsEffectivelyEnabled);
        window.Close();
    });

    [Fact]
    public Task The_open_list_of_columns_stays_open_when_another_card_arrives() => OnUi(async () =>
    {
        Board(Card("card_1", "Fix the thing"));
        var tab = new BoardsViewModel(_api, static () => RemoteSindri.Address(5000));
        await tab.Load();
        tab.Panes.Pick("card_1");
        var window = Open(new BoardsView { DataContext = tab });
        await Assert.Single(tab.Cards).Move.Run();
        Dispatcher.UIThread.RunJobs();
        var moves = Assert.Single(window.GetVisualDescendants().OfType<Button>(), static b => b.IsEffectivelyVisible && Equals(b.Content, "To Do"));

        Board(Card("card_2", "New one") + "," + Card("card_1", "Fix the thing"));
        await tab.Load();
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(["New one", "Fix the thing"], tab.Cards.Select(static c => c.Title), StringComparer.Ordinal);
        Assert.Contains(moves, window.GetVisualDescendants());
        Assert.True(moves.IsEffectivelyVisible);
        window.Close();
    });

    private static string Card(string id, string title) => $$$"""{"card":{"id":"{{{id}}}","column":"In Progress","title":"{{{title}}}","version":1}}""";

    private static Window Open(Control view)
    {
        var window = new Window { Width = 381, Height = 678, Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    private void Waiting(string rows) => _sindri.On("GET /sindri/needs-you", $$"""{"rows":[{{rows}}],"empty":null,"asOf":{{AsOf}}}""");

    private void Board(string cards) =>
        _sindri.On("GET /sindri/boards/brd_1", $$$"""{"boards":null,"board":{"board":{{{Row}}},"cards":[{{{cards}}}],"prOnly":[],"leftBehind":0}}""");

    private static Task<bool> OnUi(Func<Task> body) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(CardsStayTests).Assembly).Dispatch(
        async () =>
        {
            await body();
            return true;
        },
        TestContext.Current.CancellationToken);
}
