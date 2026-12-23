using Avalonia;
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

/// <summary>From 700 points a tab with a list shows the list and the chosen item side by side. Narrower it stays as it was.</summary>
[Trait("Lane", "integration")]
public sealed class OpenDuoTests : IDisposable
{
    private const double Closed = 381;
    private const double Upright = 585;
    private const double Open = 866;
    private const string AsOf = """{"cursor":1,"ledgerHead":1,"projectedAt":null,"rebuilding":false,"stalled":false}""";
    private const string Row = """{"id":"brd_1","name":"Sprint","columns":["To Do","In Progress"],"autoMove":false}""";

    private readonly CannedSindri _sindri = new();
    private readonly HttpClient _http;
    private readonly SindriApiClient _api;

    public OpenDuoTests()
    {
        _http = new HttpClient(_sindri);
        _api = RemoteSindri.Client(_http, new InMemoryLinkSecrets(new FakeStepGate()), ComputerId.Create("studio").Value, new FakeTimeProvider(KnownInstants.Epoch));
        _sindri.On("GET /sindri/decisions", $$"""{"decisions":[],"empty":null,"asOf":{{AsOf}}}""");
        _sindri.On("GET /sindri/boards", $$"""{"boards":[{{Row}}]}""");
    }

    public void Dispose() => _http.Dispose();

    [Theory]
    [InlineData(Closed, 2)]
    [InlineData(Upright, 2)]
    [InlineData(Open, 1)]
    public Task Needs_you_shows_one_question_beside_the_list_only_when_wide(double width, int boxes) => OnUi(async () =>
    {
        var (window, _) = await NeedsYou(width, Asked(1), Asked(2));

        Assert.Equal(boxes, Shown<TextBox>(window).Count);
        Assert.Equal(width >= 700 ? 2 : 0, RowButtons(window).Count);
        if (width >= 700)
        {
            Assert.True(Left(Shown<TextBox>(window)[0], window) > Left(RowButtons(window)[0], window) + RowButtons(window)[0].Bounds.Width);
        }

        window.Close();
    });

    [Fact]
    public Task The_picked_question_and_what_was_typed_stay_when_a_question_arrives() => OnUi(async () =>
    {
        var (window, tab) = await NeedsYou(Open, Asked(1), Asked(2));
        Tap(RowButtons(window)[1]);
        var box = Assert.Single(Shown<TextBox>(window));
        Assert.True(box.Focus());
        box.Text = "not yet";

        Waiting(Asked(0), Asked(1), Asked(2));
        await tab.Load();
        Dispatcher.UIThread.RunJobs();

        Assert.Same(box, Assert.Single(Shown<TextBox>(window)));
        Assert.Equal((true, "not yet"), (box.IsFocused, box.Text));
        Assert.Contains("Ship 2?", Texts(window), StringComparer.Ordinal);
        window.Close();
    });

    [Fact]
    public Task Folding_and_unfolding_keeps_the_picked_question_and_its_text() => OnUi(async () =>
    {
        var (window, _) = await NeedsYou(Open, Asked(1), Asked(2));
        Tap(RowButtons(window)[1]);
        Assert.Single(Shown<TextBox>(window)).Text = "not yet";

        Resize(window, Closed);
        Assert.Equal(["", "not yet"], Shown<TextBox>(window).Select(static b => b.Text ?? string.Empty), StringComparer.Ordinal);
        Resize(window, Open);

        Assert.Equal("not yet", Assert.Single(Shown<TextBox>(window)).Text);
        window.Close();
    });

    [Fact]
    public Task The_question_typed_into_when_closed_is_the_one_picked_when_opened() => OnUi(async () =>
    {
        var (window, _) = await NeedsYou(Closed, Asked(1), Asked(2));
        var second = Shown<TextBox>(window)[1];
        Assert.True(second.Focus());
        second.Text = "later";
        Dispatcher.UIThread.RunJobs();

        Resize(window, Open);

        Assert.Equal("later", Assert.Single(Shown<TextBox>(window)).Text);
        window.Close();
    });

    [Fact]
    public Task When_the_shown_question_goes_its_side_waits_for_a_tap() => OnUi(async () =>
    {
        var (window, tab) = await NeedsYou(Open, Asked(1), Asked(2), Asked(3));
        Tap(RowButtons(window)[1]);

        Waiting(Asked(1), Asked(3));
        await tab.Load();
        Dispatcher.UIThread.RunJobs();

        Assert.Empty(Shown<TextBox>(window));
        Assert.Equal([false, false], RowButtons(window).Select(static b => b.Classes.Contains("on")));
        Assert.Contains("This one no longer waits. Pick another from the list.", Texts(window), StringComparer.Ordinal);

        await tab.Load();
        Dispatcher.UIThread.RunJobs();
        Assert.Empty(Shown<TextBox>(window));

        Tap(RowButtons(window)[1]);
        _ = Assert.Single(Shown<TextBox>(window));
        Assert.Contains("Ship 3?", Texts(window), StringComparer.Ordinal);
        window.Close();
    });

    [Fact]
    public Task A_finger_on_a_row_picks_it_when_the_list_is_read_before_it_lifts() => OnUi(async () =>
    {
        var (window, tab) = await NeedsYou(Open, Asked(1), Asked(2));
        var row = RowButtons(window)[1];
        var at = row.TranslatePoint(new Point(row.Bounds.Width / 2, row.Bounds.Height / 2), window)!.Value;

        var finger = window.TouchBegin(at);
        Dispatcher.UIThread.RunJobs();
        await tab.Load();
        Dispatcher.UIThread.RunJobs();
        window.TouchEnd(finger, at);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal([false, true], RowButtons(window).Select(static b => b.Classes.Contains("on")));
        Assert.Contains("Ship 2?", Texts(window), StringComparer.Ordinal);
        window.Close();
    });

    [Fact]
    public Task A_question_that_goes_during_a_touch_shows_as_gone_when_the_finger_lifts() => OnUi(async () =>
    {
        var (window, tab) = await NeedsYou(Open, Asked(1), Asked(2));

        tab.Hold(on: true);
        Waiting(Asked(2));
        await tab.Load();
        Dispatcher.UIThread.RunJobs();
        _ = Assert.Single(Shown<TextBox>(window));

        tab.Hold(on: false);
        Dispatcher.UIThread.RunJobs();
        Assert.Empty(Shown<TextBox>(window));
        Assert.Contains("This one no longer waits. Pick another from the list.", Texts(window), StringComparer.Ordinal);
        window.Close();
    });

    [Fact]
    public Task When_the_shown_card_leaves_the_column_its_side_waits_for_a_tap() => OnUi(async () =>
    {
        var (window, tab) = await Boards(Open, Card("card_1", "First"), Card("card_2", "Second"));

        Board(Card("card_2", "Second"));
        await tab.Load();
        Dispatcher.UIThread.RunJobs();

        Assert.Empty(Shown<Expander>(window));
        Assert.Contains("This card left the column. Pick another from the list.", Texts(window), StringComparer.Ordinal);

        Resize(window, Closed);
        _ = Assert.Single(Shown<Expander>(window));
        window.Close();
    });

    [Fact]
    public Task The_column_pills_have_the_whole_width_on_the_open_phone() => OnUi(async () =>
    {
        var (window, _) = await Boards(Open, Card("card_1", "First"));
        var pill = Shown<Button>(window).First(static b => b.Classes.Contains("choice"));

        Assert.True(pill.FindAncestorOfType<WrapPanel>()!.Bounds.Width > 800);
        Assert.True(Shown<Expander>(window)[0].TranslatePoint(default, window)!.Value.Y > pill.TranslatePoint(default, window)!.Value.Y + pill.Bounds.Height);
        window.Close();
    });

    [Theory]
    [InlineData(Closed, 0, 2)]
    [InlineData(Upright, 0, 2)]
    [InlineData(Open, 2, 1)]
    public Task Boards_shows_one_card_beside_the_list_only_when_wide(double width, int rows, int cards) => OnUi(async () =>
    {
        var (window, _) = await Boards(width, Card("card_1", "First"), Card("card_2", "Second"));

        Assert.Equal(rows, RowButtons(window).Count);
        Assert.Equal(cards, Shown<Expander>(window).Count);
        window.Close();
    });

    [Fact]
    public Task The_picked_card_stays_picked_when_a_card_arrives() => OnUi(async () =>
    {
        var (window, tab) = await Boards(Open, Card("card_1", "First"), Card("card_2", "Second"));
        Tap(RowButtons(window)[1]);

        Board(Card("card_0", "Zeroth"), Card("card_1", "First"), Card("card_2", "Second"));
        await tab.Load();
        Dispatcher.UIThread.RunJobs();

        Assert.Equal([false, false, true], RowButtons(window).Select(static b => b.Classes.Contains("on")));
        window.Close();
    });

    [Theory]
    [InlineData(Closed)]
    [InlineData(Upright)]
    [InlineData(Open)]
    public Task The_two_empty_screens_put_their_heading_at_the_same_height(double width) => OnUi(async () =>
    {
        var (needs, _) = await NeedsYou(width);
        var (boards, _) = await Boards(width);

        Assert.Equal(Top("Nothing needs you", needs), Top("In Progress is empty", boards), tolerance: 1);
        needs.Close();
        boards.Close();
    });

    private static string Asked(int n) => $$"""
        {"id":"question:nightly@3:{{n.ToString(System.Globalization.CultureInfo.InvariantCulture)}}:ask","kind":"question","label":"workflow","subject":null,"item":null,"title":"Ship {{n.ToString(System.Globalization.CultureInfo.InvariantCulture)}}?","reason":"a run asks","repo":null,"urgency":"colour",
        "since":"2026-01-01T00:00:00Z","recordedOnly":false,"notice":null,"answerKind":"text","primaryAction":null,"actions":[],"cli":"x"}
        """;

    private static string Card(string id, string title) => $$$"""{"card":{"id":"{{{id}}}","column":"In Progress","title":"{{{title}}}","version":1}}""";

    private static List<T> Shown<T>(Window window)
        where T : Control => [.. window.GetVisualDescendants().OfType<T>().Where(static c => c.IsEffectivelyVisible)];

    private static List<Button> RowButtons(Window window) => [.. Shown<Button>(window).Where(static b => b.Classes.Contains("row"))];

    private static List<string?> Texts(Window window) => [.. Shown<TextBlock>(window).Where(static t => t.FindAncestorOfType<Button>() is null).Select(static t => t.Text)];

    private static double Left(Control control, Window window) => control.TranslatePoint(default, window)!.Value.X;

    private static double Top(string text, Window window) => Shown<TextBlock>(window).Single(t => string.Equals(t.Text, text, StringComparison.Ordinal)).TranslatePoint(default, window)!.Value.Y;

    private static void Tap(Button button)
    {
        button.Command!.Execute(button.CommandParameter);
        Dispatcher.UIThread.RunJobs();
    }

    private static void Resize(Window window, double width)
    {
        window.Width = width;
        Dispatcher.UIThread.RunJobs();
    }

    private static Window Show(Control view, double width)
    {
        var window = new Window { Width = width, Height = 669, Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    private async Task<(Window Window, NeedsYouViewModel Tab)> NeedsYou(double width, params string[] rows)
    {
        Waiting(rows);
        var tab = new NeedsYouViewModel(_api, static () => RemoteSindri.Address(5000), new FakeAppLock(), new FakeTimeProvider(KnownInstants.Epoch));
        await tab.Load();
        return (Show(new NeedsYouView { DataContext = tab }, width), tab);
    }

    private async Task<(Window Window, BoardsViewModel Tab)> Boards(double width, params string[] cards)
    {
        Board(cards);
        var tab = new BoardsViewModel(_api, static () => RemoteSindri.Address(5000));
        await tab.Load();
        return (Show(new BoardsView { DataContext = tab }, width), tab);
    }

    private void Waiting(params string[] rows) => _sindri.On("GET /sindri/needs-you", $$"""{"rows":[{{string.Join(',', rows)}}],"empty":null,"asOf":{{AsOf}}}""");

    private void Board(params string[] cards) =>
        _sindri.On("GET /sindri/boards/brd_1", $$$"""{"boards":null,"board":{"board":{{{Row}}},"cards":[{{{string.Join(',', cards)}}}],"prOnly":[],"leftBehind":0}}""");

    private static Task<bool> OnUi(Func<Task> body) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(OpenDuoTests).Assembly).Dispatch(
        async () =>
        {
            await body();
            return true;
        },
        TestContext.Current.CancellationToken);
}
