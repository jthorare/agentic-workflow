using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.RemoteLink.Core;
using Aw.RemoteLink.Testing;
using Aw.Sindri.Ui.iOS.Host.Fixtures;
using Aw.Sindri.Ui.Phone.Sindri;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.Theme;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Phone.Views;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>Folding the phone draws a question anew, and the box that was typed in stays typed in (issue 6854).</summary>
[Trait("Lane", "integration")]
public sealed class NeedsYouFoldTests
{
    private const double Open = 866;
    private const double Closed = 381;

    // the share of the closed phone's height that the keyboard took in the simulator: 304 of 678 points
    private const double Keys = 0.45;
    private const string AsOf = """{"cursor":1,"ledgerHead":1,"projectedAt":null,"rebuilding":false,"stalled":false}""";

    private static readonly string _draft = string.Join(
        ' ', Enumerable.Range(1, 30).Select(static n => string.Create(CultureInfo.InvariantCulture, $"Sentence {n} of the draft.")));

    public static MatrixTheoryData<double, double, bool> Folds => new([Closed, Open], [1, 1.5], [true, false]);

    // why: a real keyboard stays through the fold; where the phone says it went and came back, it rises after the box has the focus again
    [Theory]
    [MemberData(nameof(Folds))]
    public Task The_typed_box_keeps_the_focus_the_cursor_and_the_selection(double first, double text, bool kept) => OnUi(text, () =>
    {
        var (window, box) = Shown(first);
        var name = AutomationProperties.GetName(box);
        var caret = _draft.Length / 2;
        Assert.True(box.Focus());
        box.Text = _draft;
        box.CaretIndex = caret;
        (box.SelectionStart, box.SelectionEnd) = (caret - 5, caret);
        Raise(window);

        foreach (var (width, pose) in new[] { (first < Open ? Open : Closed, "folded"), (first, "folded back") })
        {
            Fold(window, width, kept);

            var now = Assert.IsType<TextBox>(window.FocusManager.GetFocusedElement());
            Assert.True(now.IsEffectivelyVisible, pose);
            Assert.Equal((name, _draft), (AutomationProperties.GetName(now), now.Text));
            Assert.Equal((caret, caret - 5, caret), (now.CaretIndex, now.SelectionStart, now.SelectionEnd));
            AssertInView(window, now, pose);
        }

        window.Close();
    });

    // why: a box left, as by a tap beside it, is not typed in any more: no keyboard comes up by itself
    [Theory]
    [InlineData(Closed)]
    [InlineData(Open)]
    public Task A_box_that_was_left_gets_no_focus_by_a_fold(double first) => OnUi(1, () =>
    {
        var (window, box) = Shown(first);
        Assert.True(box.Focus());
        box.Text = _draft;
        _ = window.FocusManager.Focus(element: null);
        Dispatcher.UIThread.RunJobs();

        foreach (var width in new[] { first < Open ? Open : Closed, first })
        {
            Fold(window, width, kept: false);

            Assert.IsNotType<TextBox>(window.FocusManager.GetFocusedElement());
        }

        window.Close();
    });

    // why: the list is held still while a person types, and lets go as the box is drawn anew: what was answered elsewhere meanwhile goes then
    [Fact]
    public Task A_question_answered_meanwhile_gives_the_keyboard_to_no_other() => OnUi(async () =>
    {
        var sindri = new CannedSindri();
        using var http = new HttpClient(sindri);
        var clock = new FakeTimeProvider(KnownInstants.Epoch);
        var api = RemoteSindri.Client(http, new InMemoryLinkSecrets(new FakeStepGate()), ComputerId.Create("studio").Value, clock);
        var tab = new NeedsYouViewModel(api, static () => RemoteSindri.Address(5000), new FakeAppLock(), clock);
        sindri.On("GET /sindri/decisions", $$"""{"decisions":[],"empty":null,"asOf":{{AsOf}}}""");
        Waiting(sindri, "first", "second");
        await tab.Load();
        var view = new PhoneView();
        view.Slot.Content = new NeedsYouView { DataContext = tab };
        var window = new Window { Width = Closed, Height = 678, Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        Assert.True(Boxes(window).Last().Focus());
        Dispatcher.UIThread.RunJobs();
        Waiting(sindri, "first");
        await tab.Load();
        Assert.Equal(2, tab.Cards.Count);

        Fold(window, Open, kept: false);

        _ = Assert.Single(tab.Cards);
        Assert.IsNotType<TextBox>(window.FocusManager.GetFocusedElement());
        window.Close();
    });

    [Fact]
    public Task Why_a_row_waits_for_the_computer_is_whole_at_the_largest_text_on_the_closed_phone() => OnUi(async () =>
    {
        var sindri = new CannedSindri();
        using var http = new HttpClient(sindri);
        var clock = new FakeTimeProvider(KnownInstants.Epoch);
        var api = RemoteSindri.Client(http, new InMemoryLinkSecrets(new FakeStepGate()), ComputerId.Create("studio").Value, clock);
        var tab = new NeedsYouViewModel(api, static () => RemoteSindri.Address(5000), new FakeAppLock(), clock);
        sindri.On("GET /sindri/decisions", $$"""{"decisions":[],"empty":null,"asOf":{{AsOf}}}""");
        sindri.On(
            "GET /sindri/needs-you",
            $$"""{"rows":[{"id":"agent-asks:crd-1","kind":"agent-asks","label":"agent","subject":null,"item":null,"title":"Print the list","reason":"The agent asked you a question.","repo":null,"urgency":"colour","since":"2026-01-01T00:00:00Z","recordedOnly":false,"notice":null,"answerKind":null,"primaryAction":null,"actions":[],"cli":"x"}],"empty":null,"asOf":{{AsOf}}}""");
        await tab.Load();
        var resources = Application.Current!.Resources;

        // iOS's largest text size draws body text at 53 points where the default is 17
        PhoneTextScale.Apply(resources, 53d / 17);
        try
        {
            var view = new PhoneView();
            view.Slot.Content = new NeedsYouView { DataContext = tab };
            var window = new Window { Width = Closed, Height = 678, Content = view };
            window.Show();
            Dispatcher.UIThread.RunJobs();

            var words = window.GetVisualDescendants().OfType<TextBlock>()
                .Single(static t => t.IsEffectivelyVisible && t.Text?.StartsWith("Only the agent's terminal", StringComparison.Ordinal) == true);
            Assert.True(words.TextLayout.Width <= words.Bounds.Width + 0.5 && words.Bounds.Width <= Closed, $"{words.TextLayout.Width} in {words.Bounds.Width}");
            window.Close();
        }
        finally
        {
            PhoneTextScale.Apply(resources, 1);
        }
    });

    private static void Waiting(CannedSindri sindri, params string[] keys) => sindri.On(
        "GET /sindri/needs-you",
        $$"""{"rows":[{{string.Join(',', keys.Select(Asked))}}],"empty":null,"asOf":{{AsOf}}}""");

    private static string Asked(string key) =>
        $$"""{"id":"question:release@3:{{key}}:ask","kind":"question","label":"workflow","subject":null,"item":null,"title":"Which port for {{key}}?","reason":"The workflow release asks.","repo":null,"urgency":"colour","since":"2026-01-01T00:00:00Z","recordedOnly":false,"notice":null,"answerKind":"text","primaryAction":null,"actions":[],"cli":"x","takesText":true,"choices":[]}""";

    // The first question that takes words; the open phone shows its box only once its row is picked.
    private static (Window Window, TextBox Box) Shown(double width)
    {
        var view = new PhoneView();
        view.Slot.Content = PhoneFixtures.Make("7b-needs-you-choices");
        var window = new Window { Width = Closed, Height = 678, Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        Fold(window, width, kept: false);
        foreach (var row in window.GetVisualDescendants().OfType<Button>().Where(static b => b.IsEffectivelyVisible && b.Classes.Contains("row")).ToList())
        {
            if (Boxes(window).Any())
            {
                break;
            }

            row.Command!.Execute(row.CommandParameter);
            Dispatcher.UIThread.RunJobs();
        }

        return (window, Boxes(window).First());
    }

    private static IEnumerable<TextBox> Boxes(Window window) => window.GetVisualDescendants().OfType<TextBox>().Where(static b => b.IsEffectivelyVisible);

    private static void Fold(Window window, double width, bool kept)
    {
        (window.Width, window.Height) = (width, width < 700 ? 678 : 669);
        if (kept)
        {
            // the sizes are told, and nothing waiting behind the layout has run yet
            Dispatcher.UIThread.RunJobs(DispatcherPriority.Render);
            Raise(window);
        }

        Dispatcher.UIThread.RunJobs();
        if (!kept && window.FocusManager.GetFocusedElement() is TextBox)
        {
            Raise(window);
        }
    }

    private static void Raise(Window window)
    {
        ((PhoneView)window.Content!).Fit(default, window.Height * Keys);
        Dispatcher.UIThread.RunJobs();
    }

    // Send whole, and the cursor's line, inside the page's scroll viewer and above the keyboard.
    private static void AssertInView(Window window, TextBox box, string pose)
    {
        var page = box.GetVisualAncestors().OfType<ScrollViewer>().First();
        var send = box.GetVisualAncestors().OfType<Control>().SelectMany(static a => a.GetVisualChildren().OfType<Button>())
            .First(static b => string.Equals(b.Content as string, "Send answer", StringComparison.Ordinal));
        var (top, edge) = (page.TranslatePoint(default, window)!.Value.Y, window.Height * (1 - Keys));
        Assert.Equal(window.Height * Keys, ((PhoneView)window.Content!).Slot.Margin.Bottom);
        var (from, to) = (send.TranslatePoint(default, window)!.Value.Y, send.TranslatePoint(new Point(0, send.Bounds.Height), window)!.Value.Y);
        var words = box.GetVisualDescendants().OfType<TextPresenter>().Single();
        var scroll = box.GetVisualDescendants().OfType<ScrollViewer>().Single();
        var caret = words.TextLayout.HitTestTextPosition(box.CaretIndex);
        var inBox = words.TranslatePoint(caret.TopLeft, scroll)!.Value.Y;
        var (head, foot) = (words.TranslatePoint(caret.TopLeft, window)!.Value.Y, words.TranslatePoint(caret.BottomLeft, window)!.Value.Y);
        var seen = string.Create(
            CultureInfo.InvariantCulture,
            $"{pose}: page {top:0} to keyboard {edge:0}, cursor {head:0}-{foot:0}, at {inBox:0} of a box that shows {scroll.Bounds.Height:0}, Send {from:0}-{to:0}");
        TestContext.Current.TestOutputHelper?.WriteLine(seen);
        Assert.True(to <= edge + 0.5 && from >= top - 0.5, seen);
        Assert.True(head >= top - 0.5 && foot <= edge + 0.5 && inBox >= -0.5 && inBox + caret.Height <= scroll.Bounds.Height + 0.5, seen);
    }

    private static Task<bool> OnUi(Func<Task> body) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(NeedsYouFoldTests).Assembly).Dispatch(
        async () =>
        {
            await body().ConfigureAwait(true);
            return true;
        },
        TestContext.Current.CancellationToken);

    private static Task OnUi(double text, Action body) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(NeedsYouFoldTests).Assembly).Dispatch(
        () =>
        {
            // why: the session's app is PhoneApp, set by TestAppBuilder
            var resources = Application.Current!.Resources;
            PhoneTextScale.Apply(resources, text);
            try
            {
                body();
            }
            finally
            {
                PhoneTextScale.Apply(resources, 1);
            }
        },
        TestContext.Current.CancellationToken);
}
