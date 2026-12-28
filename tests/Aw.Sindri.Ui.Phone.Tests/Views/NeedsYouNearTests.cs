using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media.TextFormatting;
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

#pragma warning disable MA0136 // why: the raw strings are JSON, where a line end changes nothing

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>Needs You with 50 questions builds only the cards near the screen.</summary>
[Trait("Lane", "integration")]
public sealed class NeedsYouNearTests : IDisposable
{
    private const int Questions = 50;

    // two screens of cards and one step
    private const int Few = 16;

    private const string AsOf = """{"cursor":1,"ledgerHead":1,"projectedAt":null,"rebuilding":false,"stalled":false}""";

    private readonly CannedSindri _sindri = new();
    private readonly HttpClient _http;
    private readonly NeedsYouViewModel _tab;
    private readonly List<string> _asked = [.. Enumerable.Range(0, Questions).Select(static i => Asked(i, "Question " + i.ToString(CultureInfo.InvariantCulture)))];

    public NeedsYouNearTests()
    {
        _http = new HttpClient(_sindri);
        var api = RemoteSindri.Client(_http, new InMemoryLinkSecrets(new FakeStepGate()), ComputerId.Create("studio").Value, new FakeTimeProvider(KnownInstants.Epoch));
        _sindri.On("GET /sindri/decisions", $$"""{"decisions":[],"empty":null,"asOf":{{AsOf}}}""");
        _tab = new NeedsYouViewModel(api, static () => RemoteSindri.Address(5000), new FakeAppLock(), new FakeTimeProvider(KnownInstants.Epoch));
    }

    public void Dispose() => _http.Dispose();

    [Fact]
    public Task It_opens_with_a_few_of_50_cards_built() => OnUi(async () =>
    {
        var (window, view) = await Show();

        Assert.InRange(Built(view).Count, 1, Few);
        window.Close();
    });

    [Fact]
    public Task One_changed_question_builds_one_card() => OnUi(async () =>
    {
        var (window, view) = await Show();
        var before = Built(view);

        _asked[1] = Asked(1, "A new name");
        await Read();

        var after = Built(view);
        Assert.Equal(before.Count, after.Count);
        Assert.Single(after.Except(before));
        window.Close();
    });

    [Fact]
    public Task A_text_size_change_lays_out_few_cards_and_keeps_the_top_one() => OnUi(async () =>
    {
        try
        {
            var (window, view) = await Show();
            ScrollTo(view, 500);
            var top = Top(view);
            var titles = Titles(view);

            PhoneTextScale.Apply(Application.Current!.Resources, 1.5);
            Dispatcher.UIThread.RunJobs();

            Assert.InRange(titles.Count(pair => !ReferenceEquals(pair.Value, Titles(view)[pair.Key])), 1, Few);
            Assert.Same(top, Top(view));
            window.Close();
        }
        finally
        {
            PhoneTextScale.Apply(Application.Current!.Resources, 1);
        }
    });

    [Fact]
    public Task A_read_that_puts_questions_above_keeps_the_top_card() => OnUi(async () =>
    {
        var (window, view) = await Show();
        ScrollTo(view, 800);
        var top = Top(view);

        _asked.InsertRange(0, Enumerable.Range(100, 10).Select(static i => Asked(i, "Newer")));
        await Read();

        Assert.Same(top, Top(view));
        window.Close();
    });

    // why: every card is as high as the next, so one added or taken above changes nothing about the list's height
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task A_read_that_adds_or_takes_one_question_above_keeps_the_top_card(bool adds) => OnUi(async () =>
    {
        var (window, view) = await Show();
        ScrollTo(view, 500);
        var top = Top(view);

        if (adds)
        {
            _asked.Insert(0, Asked(100, "Newer"));
        }
        else
        {
            _asked.RemoveAt(0);
        }

        await Read();

        Assert.Same(top, Top(view));
        window.Close();
    });

    // why: four cards are one step, so the list has built all there was and none of its heights changes when a fifth arrives
    [Fact]
    public Task A_question_that_arrives_at_the_end_of_four_is_built_without_a_scroll() => OnUi(async () =>
    {
        _asked.RemoveRange(4, Questions - 4);
        var (window, view) = await Show();
        ScrollTo(view, Scroll(view).Extent.Height);

        _asked.Add(Asked(4, "Question 4"));
        await Read();

        Assert.Equal(5, Built(view).Count);
        window.Close();
    });

    [Fact]
    public Task A_question_answered_elsewhere_goes() => OnUi(async () =>
    {
        var (window, view) = await Show();

        _asked.RemoveAt(1);
        await Read();

        Assert.DoesNotContain(Built(view), static c => string.Equals(((NeedsYouCard)c.DataContext!).Title, "Question 1", StringComparison.Ordinal));
        Assert.InRange(Built(view).Count, 1, Few);
        window.Close();
    });

    [Fact]
    public Task A_fling_to_the_end_comes_to_every_card() => OnUi(async () =>
    {
        var (window, view) = await Show();

        for (var i = 0; i < Questions && Built(view).Count < Questions; i++)
        {
            ScrollTo(view, Scroll(view).Extent.Height);
        }

        Assert.Equal(Questions, Built(view).Count);
        window.Close();
    });

    [Fact]
    public Task The_typed_box_keeps_its_focus_and_words_across_a_fold() => OnUi(async () =>
    {
        var (window, view) = await Show();
        _tab.Panes.Seek(Id(30));
        Dispatcher.UIThread.RunJobs();
        var box = Built(view).Single(static c => c.DataContext is NeedsYouCard { Title: "Question 30" }).GetVisualDescendants().OfType<TextBox>().Single();
        Assert.True(box.Focus());
        (box.Text, box.CaretIndex) = ("not yet", 3);

        foreach (var width in (double[])[866, 381])
        {
            window.Width = width;
            Dispatcher.UIThread.RunJobs();

            var now = Assert.IsType<TextBox>(window.FocusManager.GetFocusedElement());
            Assert.Equal(("Question 30", "not yet", 3), (((NeedsYouCard)now.DataContext!).Title, now.Text, now.CaretIndex));
        }

        window.Close();
    });

    // why: VoiceOver moves only to what is built, and nothing tells it that there is more
    [Fact]
    public Task While_the_screen_is_read_aloud_every_card_is_built() => OnUi(async () =>
    {
        var resources = Application.Current!.Resources;
        var (window, view) = await Show();
        try
        {
            resources["Phone.ReadsAloud"] = true;
            Dispatcher.UIThread.RunJobs();

            Assert.Equal(Questions, Built(view).Count);
        }
        finally
        {
            resources["Phone.ReadsAloud"] = false;
        }

        window.Close();
    });

    private static string Id(int i) => $"question:nightly@{i.ToString(CultureInfo.InvariantCulture)}:12:ask";

    private static string Asked(int i, string title) => $$"""
        {"id":"{{Id(i)}}","kind":"question","label":"workflow","subject":null,"item":null,"title":"{{title}}","reason":"a run asks","repo":null,"urgency":"colour",
        "since":"2026-01-01T00:00:00Z","recordedOnly":false,"notice":null,"answerKind":"text","primaryAction":null,"actions":[],"cli":"x"}
        """;

    private static List<Control> Built(NeedsYouView view) => [.. view.Stacked.GetRealizedContainers()];

    private static ScrollViewer Scroll(NeedsYouView view) => view.Stacked.FindAncestorOfType<ScrollViewer>()!;

    private static void ScrollTo(NeedsYouView view, double y)
    {
        var scroll = Scroll(view);
        scroll.Offset = new Vector(0, Math.Clamp(y, 0, Math.Max(0, scroll.Extent.Height - scroll.Viewport.Height)));
        Dispatcher.UIThread.RunJobs();
    }

    // The card at the top edge.
    private static object? Top(NeedsYouView view) =>
        Built(view).First(c => c.TranslatePoint(default, Scroll(view))!.Value.Y + c.Bounds.Height > 0).DataContext;

    private static Dictionary<object, TextLayout> Titles(NeedsYouView view) => Built(view)
        .ToDictionary(static c => c.DataContext!, static c => c.GetVisualDescendants().OfType<TextBlock>().First().TextLayout);

    private static Task<bool> OnUi(Func<Task> body) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(NeedsYouNearTests).Assembly).Dispatch(
        async () =>
        {
            await body();
            return true;
        },
        TestContext.Current.CancellationToken);

    private async Task Read()
    {
        _sindri.On("GET /sindri/needs-you", $$"""{"rows":[{{string.Join(',', _asked)}}],"empty":null,"asOf":{{AsOf}}}""");
        await _tab.Load();
        Dispatcher.UIThread.RunJobs();
    }

    private async Task<(Window Window, NeedsYouView View)> Show()
    {
        await Read();
        var view = new NeedsYouView { DataContext = _tab };
        var window = new Window { Width = 381, Height = 678, Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return (window, view);
    }
}
