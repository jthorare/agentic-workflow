using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.RemoteLink.Core;
using Aw.RemoteLink.Testing;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.iOS.Host.Fixtures;
using Aw.Sindri.Ui.Phone.Sindri;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Phone.Views;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>A long list draws the rows near the screen only, and keeps its place, its choice and what is typed. Its foot fades out and no desktop scroll bar stands beside it.</summary>
[Trait("Lane", "integration")]
public sealed class LongListTests : IDisposable
{
    private const double Open = 866;
    private const double Closed = 381;
    private const int Many = 200;
    private const string AsOf = """{"cursor":1,"ledgerHead":1,"projectedAt":null,"rebuilding":false,"stalled":false}""";
    private const string Row = """{"id":"brd_1","name":"Sprint","columns":["In Progress"],"autoMove":false}""";

    private readonly CannedSindri _sindri = new();
    private readonly HttpClient _http;
    private readonly SindriApiClient _api;
    private readonly FakeTimeProvider _clock = new(KnownInstants.Epoch);

    public LongListTests()
    {
        _http = new HttpClient(_sindri);
        _api = RemoteSindri.Client(_http, new InMemoryLinkSecrets(new FakeStepGate()), ComputerId.Create("studio").Value, _clock);
        _sindri.On("GET /sindri/boards", $$"""{"boards":[{{Row}}]}""");
    }

    public void Dispose()
    {
        _http.Dispose();
        _sindri.Dispose();
    }

    [Theory]
    [InlineData(Closed)]
    [InlineData(Open)]
    public Task A_column_of_two_hundred_cards_draws_few_rows_and_a_read_keeps_the_place(double width) => OnUi(async () =>
    {
        Board(Enumerable.Range(0, Many));
        var tab = new BoardsViewModel(_api, Address);
        await tab.Load();
        var window = Show(new BoardsView { DataContext = tab }, width);
        Assert.InRange(Rows(window).Count, 5, 25);

        var list = Rows(window)[0].FindAncestorOfType<ScrollViewer>()!;
        list.Offset = new Vector(0, 4000);
        Dispatcher.UIThread.RunJobs();
        Assert.InRange(Rows(window).Count, 5, 25);
        var (before, at) = (Seen(window, list), list.Offset);

        Board(Enumerable.Range(0, Many));
        await tab.Load();
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(at, list.Offset);
        Assert.Equal(before, Seen(window, list), ReferenceEqualityComparer.Instance);
        window.Close();
    });

    [Fact]
    public Task Many_questions_draw_few_cards_and_keep_what_is_typed_through_scrolling_and_a_fold() => OnUi(async () =>
    {
        Questions(Many);
        var tab = new NeedsYouViewModel(_api, Address, new FakeAppLock(), _clock);
        await tab.Load();
        var window = Show(new NeedsYouView { DataContext = tab }, Closed);
        Assert.InRange(Boxes(window).Count, 2, 15);

        var list = Boxes(window)[0].GetVisualAncestors().OfType<ScrollViewer>().First();
        Boxes(window)[0].Text = "typed first";
        list.Offset = new Vector(0, 8000);
        Dispatcher.UIThread.RunJobs();
        Assert.InRange(Boxes(window).Count, 2, 15);

        var box = Boxes(window)[1];
        var card = Assert.IsType<NeedsYouCard>(box.DataContext);
        Assert.True(box.Focus());
        (box.Text, box.CaretIndex) = ("typed here", 5);
        Dispatcher.UIThread.RunJobs();
        foreach (var width in new[] { Open, Closed })
        {
            window.Width = width;
            Dispatcher.UIThread.RunJobs();
            var now = Assert.IsType<TextBox>(window.FocusManager.GetFocusedElement());
            Assert.Equal(card.Id, Assert.IsType<NeedsYouCard>(now.DataContext).Id);
            Assert.Equal(("typed here", 5), (now.Text, now.CaretIndex));
            Assert.True(now.IsEffectivelyVisible);
        }

        _ = window.FocusManager.Focus(element: null);
        Boxes(window)[0].FindAncestorOfType<ScrollViewer>()!.Offset = default;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("typed first", Boxes(window)[0].Text);
        window.Close();
    });

    [Fact]
    public Task The_card_in_front_far_down_is_the_picked_row_in_view_once_the_phone_opens() => OnUi(async () =>
    {
        Questions(Many);
        var tab = new NeedsYouViewModel(_api, Address, new FakeAppLock(), _clock);
        await tab.Load();
        var window = Show(new NeedsYouView { DataContext = tab }, Closed);
        Boxes(window)[0].GetVisualAncestors().OfType<ScrollViewer>().First().Offset = new Vector(0, 9000);
        Dispatcher.UIThread.RunJobs();

        window.Width = Open;
        Dispatcher.UIThread.RunJobs();

        Assert.NotSame(tab.Cards[0], tab.Panes.Picked);
        var row = Assert.Single(Rows(window), static r => r.Classes.Contains("on"));
        var list = row.FindAncestorOfType<ScrollViewer>()!;
        Assert.InRange(row.TranslatePoint(default, list)!.Value.Y, -0.5, list.Bounds.Height - row.Bounds.Height + 0.5);
        window.Close();
    });

    [Fact]
    public Task A_tab_nobody_opened_has_no_view_and_one_that_was_opened_keeps_it() => OnUi(() =>
    {
        var home = (HomeViewModel)PhoneFixtures.Make("6-home");
        var window = Show(home, Closed);
        Assert.Empty(window.GetVisualDescendants().OfType<NeedsYouView>());
        Assert.Empty(window.GetVisualDescendants().OfType<PhoneWallView>());

        home.Tab = "Needs You";
        Dispatcher.UIThread.RunJobs();
        var needs = Assert.Single(window.GetVisualDescendants().OfType<NeedsYouView>());
        home.Tab = "Boards";
        home.Tab = "Needs You";
        Dispatcher.UIThread.RunJobs();

        Assert.Same(needs, Assert.Single(window.GetVisualDescendants().OfType<NeedsYouView>()));
        window.Close();
        return Task.CompletedTask;
    });

    [Theory]
    [InlineData("6c-boards-picker")]
    [InlineData("6q-edit-card-sheet")]
    [InlineData("R5-review-submit")]
    public Task A_sheet_longer_than_the_closed_phone_shows_no_desktop_scroll_bar(string name) => OnUi(() =>
    {
        var window = Show(PhoneFixtures.Make(name), Closed);

        Assert.DoesNotContain(window.GetVisualDescendants().OfType<ScrollBar>(), static b => b.IsEffectivelyVisible && b.FindAncestorOfType<TextBox>() is null);
        window.Close();
        return Task.CompletedTask;
    });

    public static MatrixTheoryData<string, double> Lists => new(["6-home", "6c-card", "7-needs-you", "7b-needs-you-choices", "10-usage", "P1-projects-needs-me", "P3-project-sheet-detail", "R1-reviews-queue"], [Closed, Open]);

    [Theory]
    [MemberData(nameof(Lists))]
    public Task A_tab_s_list_shows_no_scroll_bar_and_fades_out_over_the_tab_bar(string name, double width) => OnUi(() =>
    {
        var window = Show(PhoneFixtures.Make(name), width);

        Assert.DoesNotContain(window.GetVisualDescendants().OfType<ScrollBar>(), static b => b.IsEffectivelyVisible && b.FindAncestorOfType<TextBox>() is null);
        var bar = window.GetVisualDescendants().OfType<Border>().Single(static b => b.Classes.Contains("tab-bar"));
        var foot = bar.TranslatePoint(default, window)!.Value.Y;
        var fades = window.GetVisualDescendants().OfType<Border>().Where(static b => b.IsEffectivelyVisible && b.Classes.Contains("list-fade")).ToList();
        Assert.NotEmpty(fades);
        Assert.All(fades, fade =>
        {
            Assert.False(fade.IsHitTestVisible);
            Assert.InRange(fade.TranslatePoint(new Point(0, fade.Bounds.Height), window)!.Value.Y, foot - 0.5, foot + 0.5);
            var stops = Assert.IsType<IGradientBrush>(fade.OpacityMask, exactMatch: false).GradientStops;
            Assert.Equal(255, Alpha(fade.Background));
            Assert.Equal([0, 255, 255], stops.Select(static s => (int)s.Color.A));
            // At its end the list stands clear of the fade, so nothing stays dimmed.
            var list = fade.GetVisualParent()!.GetVisualChildren().OfType<ScrollViewer>().First();
            Assert.True(((Control)list.Content!).Margin.Bottom >= fade.Bounds.Height);
        });
        window.Close();
        return Task.CompletedTask;
    });

    [Theory]
    [InlineData("6-home")]
    [InlineData("8-live-wall")]
    [InlineData("10-usage")]
    public Task More_is_a_plain_button_on_every_tab(string name) => OnUi(() =>
    {
        var window = Show(PhoneFixtures.Make(name), Closed);

        var more = window.GetVisualDescendants().OfType<Button>().Single(static b => string.Equals(b.Name, "More", StringComparison.Ordinal));

        Assert.Equal((0, 0), (Alpha(more.Background), Alpha(more.BorderBrush)));
        window.Close();
        return Task.CompletedTask;
    });

    private static int Alpha(IBrush? brush) => (brush as ISolidColorBrush)?.Color.A ?? 0;

    private static Uri Address() => RemoteSindri.Address(5000);

    private static List<Button> Rows(Window window) =>
        [.. window.GetVisualDescendants().OfType<Button>().Where(static b => b.IsEffectivelyVisible && b.Classes.Contains("row"))];

    private static List<TextBox> Boxes(Window window) =>
        [.. window.GetVisualDescendants().OfType<TextBox>().Where(static b => b.IsEffectivelyVisible).OrderBy(b => b.TranslatePoint(default, window)!.Value.Y)];

    private static List<Button> Seen(Window window, ScrollViewer list) =>
        [.. Rows(window).Where(r => r.TranslatePoint(default, list)!.Value.Y is var y && y > -r.Bounds.Height && y < list.Bounds.Height)];

    private static Window Show(object content, double width)
    {
        var view = new PhoneView();
        view.Slot.Content = content;
        var window = new Window { Width = width, Height = 678, Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    private void Board(IEnumerable<int> cards) => _sindri.On(
        "GET /sindri/boards/brd_1",
        $$$"""{"boards":null,"board":{"board":{{{Row}}},"cards":[{{{string.Join(',', cards.Select(Card))}}}],"prOnly":[],"leftBehind":0}}""");

    // Titles of one to three lines, so the rows have different heights.
    private static string Card(int n)
    {
        var title = string.Create(CultureInfo.InvariantCulture, $"Card {n}") + string.Concat(Enumerable.Repeat(" with some more words to wrap", n % 3));
        return string.Create(CultureInfo.InvariantCulture, $$$"""{"card":{"id":"card_{{{n}}}","column":"In Progress","title":"{{{title}}}","version":1}}""");
    }

    private void Questions(int count) => _sindri.On(
        "GET /sindri/needs-you",
        $$"""{"rows":[{{string.Join(',', Enumerable.Range(0, count).Select(Question))}}],"empty":null,"asOf":{{AsOf}}}""");

    private static string Question(int n) => string.Create(
        CultureInfo.InvariantCulture,
        $$"""{"id":"question:release@3:{{n}}:ask","kind":"question","label":"workflow","subject":null,"item":null,"title":"Question {{n}}","reason":"asks","repo":null,"urgency":"colour","since":"2026-01-01T00:00:00Z","recordedOnly":false,"notice":null,"answerKind":"text","primaryAction":null,"actions":[],"cli":"x","takesText":true,"choices":[]}""");

    private static Task<bool> OnUi(Func<Task> body) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(LongListTests).Assembly).Dispatch(
        async () =>
        {
            await body().ConfigureAwait(true);
            return true;
        },
        TestContext.Current.CancellationToken);
}
