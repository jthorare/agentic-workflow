using System.Globalization;
using Avalonia;
using Avalonia.Automation;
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

    private static readonly string _long = string.Concat(Enumerable.Repeat("The checks pass and the change is small. ", 120));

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
        var said = Assert.Single(Shown<TextBlock>(window), static t => t.Text?.StartsWith("This one no longer waits", StringComparison.Ordinal) == true);
        Assert.Equal(AutomationLiveSetting.Polite, AutomationProperties.GetLiveSetting(said));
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
        _ = Assert.Single(RowButtons(window));
        window.Close();
    });

    [Fact]
    public Task The_open_phone_has_the_board_its_columns_and_every_button_in_one_row() => OnUi(async () =>
    {
        var (window, _) = await Boards(Open, Card("card_1", "First"));
        var pills = Shown<Button>(window).Where(static b => b.Classes.Contains("choice")).ToList();

        Assert.Equal(7, pills.Count);
        _ = Assert.Single(pills.Select(b => b.TranslatePoint(default, window)!.Value.Y).Distinct());
        var foot = pills[0].TranslatePoint(new Point(0, pills[0].Bounds.Height), window)!.Value.Y;
        Assert.True(Shown<Expander>(window)[0].TranslatePoint(default, window)!.Value.Y > foot);
        window.Close();
    });

    [Fact]
    public Task Another_question_opens_at_its_top_and_the_same_one_stays_where_it_was() => OnUi(async () =>
    {
        var (window, tab) = await NeedsYou(Open, Asked(1, _long), Asked(2, _long));
        var side = Shown<TextBox>(window)[0].FindAncestorOfType<ScrollViewer>()!;
        side.Offset = new Vector(0, 200);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(200, side.Offset.Y);

        Waiting(Asked(1, _long + " and more"), Asked(2, _long));
        await tab.Load();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(200, side.Offset.Y);

        Tap(ScrollTo(window, () => RowButtons(window).Find(static b => IsRow(b, 2))));
        Assert.Equal(0, side.Offset.Y);
        window.Close();
    });

    [Fact]
    public Task A_row_says_its_summary_and_whether_it_is_selected_and_keeps_its_button() => OnUi(async () =>
    {
        var (window, tab) = await NeedsYou(Open, Asked(1), Asked(2));
        var rows = RowButtons(window);
        Assert.Equal(["Ship 1?, a run asks, selected", "Ship 2?, a run asks"], rows.Select(AutomationProperties.GetName), StringComparer.Ordinal);

        Tap(rows[1]);
        Waiting(Asked(1, "a run asks again"), Asked(2));
        await tab.Load();
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(["Ship 1?, a run asks again", "Ship 2?, a run asks, selected"], rows.Select(AutomationProperties.GetName), StringComparer.Ordinal);
        Assert.Equal(rows, RowButtons(window));
        window.Close();
    });

    [Fact]
    public Task Opening_the_phone_while_typing_lets_the_list_go() => OnUi(async () =>
    {
        var (window, tab) = await NeedsYou(Closed, Asked(1), Asked(2));
        Assert.True(Shown<TextBox>(window)[1].Focus());
        Dispatcher.UIThread.RunJobs();
        Waiting(Asked(2));
        await tab.Load();
        Assert.Equal(2, tab.Cards.Count);

        Resize(window, Open);

        // why: the box stays typed in, and the list lets go as it is drawn anew (issue 6854)
        _ = Assert.Single(tab.Cards);
        Assert.Same(Assert.Single(Shown<TextBox>(window)), window.FocusManager.GetFocusedElement());
        window.Close();
    });

    [Fact]
    public Task Opening_the_phone_picks_the_question_that_was_scrolled_to_and_shows_its_row() => OnUi(async () =>
    {
        var (window, _) = await NeedsYou(Closed, [.. Enumerable.Range(1, 20).Select(static n => Asked(n))]);
        _ = ScrollTo(window, () => Box(window, 18));
        var top = TopCard(window);
        Assert.NotEqual("Ship 1?", top.Title, StringComparer.Ordinal);

        Resize(window, Open);

        Assert.Same(top, Assert.Single(Shown<TextBox>(window)).DataContext);
        var row = Assert.Single(RowButtons(window), static b => b.Classes.Contains("on"));
        Assert.Equal(top.Title, Assert.IsType<ListRow>(row.DataContext).Title);
        Assert.InRange(row.TranslatePoint(default, window)!.Value.Y, 0, 669 - row.Bounds.Height);
        window.Close();
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task Opening_the_phone_keeps_the_question_in_front_of_you_with_long_ones_above(bool typing) => OnUi(async () =>
    {
        var (window, _) = await NeedsYou(Closed, [.. Enumerable.Range(1, 8).Select(static n => Asked(n, _long))]);
        var box = ScrollTo(window, () => Box(window, 4));
        if (typing)
        {
            Assert.True(box.Focus());
            Dispatcher.UIThread.RunJobs();
        }

        var question = Assert.IsType<NeedsYouCard>(box.DataContext);
        for (var time = 0; time < 2; time++)
        {
            Resize(window, Open);
            Assert.True(IsRow(Assert.Single(RowButtons(window), static b => b.Classes.Contains("on")), 4));
            Assert.Same(question, Assert.Single(Shown<TextBox>(window)).DataContext);
            Assert.Same(question.SendReply, Assert.Single(Shown<Button>(window), static b => string.Equals(b.Content as string, "Send answer", StringComparison.Ordinal)).Command);
            Resize(window, Closed);
        }

        window.Close();
    });

    [Fact]
    public Task Approve_belongs_to_the_question_that_was_at_the_top_before_the_phone_opened() => OnUi(async () =>
    {
        _sindri.On("GET /sindri/decisions", $$"""{"decisions":[{{Waits.Decision("DEC-9")}}],"empty":null,"asOf":{{AsOf}}}""");
        var (window, _) = await NeedsYou(Closed, Asked(1, _long), Asked(2, _long), Waits.Row("DEC-9", risky: false), Asked(3, _long));
        var approve = ScrollTo(window, () => AnswerButtons.Named(window, "Approve").FirstOrDefault());
        var command = approve.Command; // why: read before opening; a button that left the screen has no command any more
        Assert.NotNull(command);
        var list = approve.FindAncestorOfType<ScrollViewer>()!;
        list.Offset += new Vector(0, Top("Title of DEC-9", window) - 20);
        Dispatcher.UIThread.RunJobs();

        for (var time = 0; time < 2; time++)
        {
            Resize(window, Open);
            Assert.Same(command, Approve(window).Command);
            Assert.Contains("Title of DEC-9", Texts(window), StringComparer.Ordinal);
            Resize(window, Closed);
        }

        window.Close();
    });

    [Fact]
    public Task A_row_picked_on_the_open_phone_wins_over_what_was_scrolled_to_before() => OnUi(async () =>
    {
        var (window, _) = await NeedsYou(Closed, Asked(1), Asked(2), Asked(3), Asked(4), Asked(5), Asked(6), Asked(7), Asked(8));
        _ = ScrollTo(window, () => Box(window, 8));
        Resize(window, Open);
        Tap(RowButtons(window)[6]);

        Resize(window, Closed);
        Resize(window, Open);

        Assert.Equal(6, RowButtons(window).FindIndex(static b => b.Classes.Contains("on")));
        window.Close();
    });

    [Fact]
    public Task The_first_card_follows_the_pills_closely_on_the_closed_phone() => OnUi(async () =>
    {
        var (window, _) = await Boards(Closed, Card("card_1", "First"));
        var pill = Shown<Button>(window).Last(static b => b.Classes.Contains("choice"));

        var gap = Top("First", window) - pill.TranslatePoint(default, window)!.Value.Y - pill.Bounds.Height;
        Assert.InRange(gap, 0, 40);
        window.Close();
    });

    [Theory]
    [InlineData(Closed, 2, 0)]
    [InlineData(Upright, 2, 0)]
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

    [Fact]
    public Task A_choice_button_answers_the_picked_question_after_a_fold() => OnUi(async () =>
    {
        const string Choices = ",\"choices\":[\"yes\",\"no\"]}";
        var (window, _) = await NeedsYou(Open, Asked(1)[..^1] + Choices, Asked(2)[..^1] + Choices);
        _sindri.On("POST /sindri/workflow-runs/nightly%403%3A2/nodes/ask/answer", "{}");
        Tap(RowButtons(window)[1]);

        Resize(window, Closed);
        Resize(window, Open);
        Tap(Assert.Single(AnswerButtons.Named(window, "yes")));

        Assert.Equal(["POST /sindri/workflow-runs/nightly%403%3A2/nodes/ask/answer"], _sindri.Calls.Where(static c => c.StartsWith("POST", StringComparison.Ordinal)), StringComparer.Ordinal);
        window.Close();
    });

    [Fact]
    public Task A_refusal_for_a_question_that_is_not_shown_marks_its_row_and_waits_there() => OnUi(async () =>
    {
        const string Choices = ",\"choices\":[\"yes\"]}";
        var (window, tab) = await NeedsYou(Open, Asked(1)[..^1] + Choices, Asked(2)[..^1] + Choices);
        _sindri.On("POST /sindri/workflow-runs/nightly%403%3A1/nodes/ask/answer", """{"title":"SND-HOME-017","detail":"It changed."}""", System.Net.HttpStatusCode.Conflict);
        var sending = _sindri.Hold("POST /sindri/workflow-runs/nightly%403%3A1/nodes/ask/answer");
        var sent = tab.Cards[0].Choices[0].Send.Run();
        Tap(RowButtons(window)[1]);

        sending.SetResult();
        await sent;

        Dispatcher.UIThread.RunJobs();

        Assert.Equal([true, false], RowButtons(window).Select(static b => b.GetVisualDescendants().OfType<TextBlock>().Any(static t => t.IsEffectivelyVisible && string.Equals(t.Text, "Your answer didn't go through", StringComparison.Ordinal))));
        Assert.Contains("Ship 2?", Texts(window), StringComparer.Ordinal);
        Assert.DoesNotContain("It changed.", Texts(window), StringComparer.Ordinal);
        Assert.Null(tab.Refused.Text);
        Tap(RowButtons(window)[0]);
        Assert.Contains("It changed.", Texts(window), StringComparer.Ordinal);
        window.Close();
    });

    private static string Asked(int n, string reason = "a run asks") => $$"""
        {"id":"question:nightly@3:{{n.ToString(CultureInfo.InvariantCulture)}}:ask","kind":"question","label":"workflow","subject":null,"item":null,"title":"Ship {{n.ToString(CultureInfo.InvariantCulture)}}?","reason":"{{reason}}","repo":null,"urgency":"colour",
        "since":"2026-01-01T00:00:00Z","recordedOnly":false,"notice":null,"answerKind":"text","primaryAction":null,"actions":[],"cli":"x"}
        """;

    private static string Card(string id, string title) => $$$"""{"card":{"id":"{{{id}}}","column":"In Progress","title":"{{{title}}}","version":1}}""";

    private static List<T> Shown<T>(Window window)
        where T : Control => [.. window.GetVisualDescendants().OfType<T>().Where(static c => c.IsEffectivelyVisible)];

    private static List<Button> RowButtons(Window window) => [.. Shown<Button>(window).Where(static b => b.Classes.Contains("row"))];

    private static List<string?> Texts(Window window) => [.. Shown<TextBlock>(window).Where(static t => t.FindAncestorOfType<Button>() is null).Select(static t => t.Text)];

    private static double Left(Control control, Window window) => control.TranslatePoint(default, window)!.Value.X;

    private static bool IsRow(Button row, int n) =>
        string.Equals((row.DataContext as ListRow)?.Title, string.Create(CultureInfo.InvariantCulture, $"Ship {n}?"), StringComparison.Ordinal);

    private static TextBox? Box(Window window, int n)
    {
        var id = string.Create(CultureInfo.InvariantCulture, $"question:nightly@3:{n}:ask");
        return Shown<TextBox>(window).Find(b => string.Equals((b.DataContext as NeedsYouCard)?.Id, id, StringComparison.Ordinal));
    }

    // Scrolls the list down as a finger does: a long list makes only what is near the screen.
    private static T ScrollTo<T>(Window window, Func<T?> find)
        where T : Control
    {
        var items = Shown<ItemsControl>(window).First(static i => i is { ItemsPanelRoot: VirtualizingStackPanel, ItemCount: > 0 });
        var list = items.FindAncestorOfType<ScrollViewer>()!;
        for (var step = 0; find() is null && step < 100; step++)
        {
            list.Offset += new Vector(0, 300);
            Dispatcher.UIThread.RunJobs();
        }

        var found = Assert.IsType<T>(find(), exactMatch: false);
        found.BringIntoView();
        Dispatcher.UIThread.RunJobs();
        return found;
    }

    private static Button Approve(Window window) => Assert.Single(AnswerButtons.Named(window, "Approve"));

    // The first card, from the top, of which a finger's width (44 points, its gap included) is on the screen.
    private static NeedsYouCard TopCard(Window window) => Assert.IsType<NeedsYouCard>(Shown<Border>(window)
        .First(b => b.Classes.Contains("phone-card") && b.DataContext is NeedsYouCard && b.TranslatePoint(default, window)!.Value.Y + b.Bounds.Height + b.Margin.Bottom >= 44).DataContext);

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
