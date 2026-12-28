using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.RemoteLink.Core;
using Aw.RemoteLink.Testing;
using Aw.Sindri.Ui.Phone.Sindri;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Phone.Views;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>What can happen between a fold and the moment the new box takes the focus (issue 6854).</summary>
[Trait("Lane", "integration")]
public sealed class NeedsYouFoldGapTests
{
    private const double Open = 866;
    private const double Closed = 381;
    private const string Words = "one two three four five six";
    private const string AsOf = """{"cursor":1,"ledgerHead":1,"projectedAt":null,"rebuilding":false,"stalled":false}""";

    [Fact]
    public Task A_box_tapped_before_the_focus_moved_keeps_it() => OnUi(Open, window =>
    {
        _ = Typed(window);
        Resize(window, Closed);
        var other = Boxes(window)[1];
        Assert.True(other.Focus());

        Dispatcher.UIThread.RunJobs();

        Assert.Same(other, window.FocusManager.GetFocusedElement());
    });

    [Theory]
    [InlineData(Closed)]
    [InlineData(Open)]
    public Task A_selection_made_backwards_stays_backwards(double first) => OnUi(first, window =>
    {
        var box = Typed(window);
        // why: the cursor first, as setting it drops a selection
        (box.CaretIndex, box.SelectionStart, box.SelectionEnd) = (4, 12, 4);
        Assert.Equal((4, 12, 4), (box.CaretIndex, box.SelectionStart, box.SelectionEnd));

        Resize(window, first < Open ? Open : Closed);
        Dispatcher.UIThread.RunJobs();

        var now = Assert.IsType<TextBox>(window.FocusManager.GetFocusedElement());
        Assert.NotSame(box, now);
        Assert.Equal((4, 12, 4), (now.CaretIndex, now.SelectionStart, now.SelectionEnd));
    });

    [Theory]
    [InlineData(Closed)]
    [InlineData(Open)]
    public Task A_fold_and_back_before_the_focus_moved_keeps_the_box(double first) => OnUi(first, window =>
    {
        var box = Typed(window);
        (box.CaretIndex, box.SelectionStart, box.SelectionEnd) = (12, 4, 12);
        var name = box.DataContext;

        Resize(window, first < Open ? Open : Closed);
        Resize(window, first);
        Dispatcher.UIThread.RunJobs();

        var now = Assert.IsType<TextBox>(window.FocusManager.GetFocusedElement());
        Assert.True(now.IsEffectivelyVisible);
        Assert.Same(name, now.DataContext);
        Assert.Equal((12, 4, 12), (now.CaretIndex, now.SelectionStart, now.SelectionEnd));
    });

    [Theory]
    [InlineData(Closed)]
    [InlineData(Open)]
    public Task A_draft_shortened_before_the_focus_moved_keeps_the_cursor_inside_it(double first) => OnUi(first, window =>
    {
        var box = Typed(window);
        (box.CaretIndex, box.SelectionStart, box.SelectionEnd) = (Words.Length, 12, Words.Length);
        var item = box.DataContext;

        Resize(window, first < Open ? Open : Closed);
        Boxes(window).Single(b => ReferenceEquals(b.DataContext, item)).Text = "one";
        Dispatcher.UIThread.RunJobs();

        var now = Assert.IsType<TextBox>(window.FocusManager.GetFocusedElement());
        Assert.Equal("one", now.Text);
        Assert.Equal((3, 3, 3), (now.CaretIndex, now.SelectionStart, now.SelectionEnd));
    });

    // The first question's box, typed in; the open phone draws it once its question is picked.
    private static TextBox Typed(Window window)
    {
        var box = Boxes(window)[0];
        Assert.True(box.Focus());
        box.Text = Words;
        Dispatcher.UIThread.RunJobs();
        return box;
    }

    private static List<TextBox> Boxes(Window window) => [.. window.GetVisualDescendants().OfType<TextBox>().Where(static b => b.IsEffectivelyVisible)];

    // why: the sizes are told and laid out, and nothing waiting behind the layout has run yet
    private static void Resize(Window window, double width)
    {
        (window.Width, window.Height) = (width, width < 700 ? 678 : 669);
        Dispatcher.UIThread.RunJobs(DispatcherPriority.Render);
    }

    private static string Asked(string key) =>
        $$"""{"id":"question:release@3:{{key}}:ask","kind":"question","label":"workflow","subject":null,"item":null,"title":"Which port for {{key}}?","reason":"The workflow release asks.","repo":null,"urgency":"colour","since":"2026-01-01T00:00:00Z","recordedOnly":false,"notice":null,"answerKind":"text","primaryAction":null,"actions":[],"cli":"x","takesText":true,"choices":[]}""";

    private static Task<bool> OnUi(double width, Action<Window> body) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(NeedsYouFoldGapTests).Assembly).Dispatch(
        async () =>
        {
            var sindri = new CannedSindri();
            using var http = new HttpClient(sindri);
            var clock = new FakeTimeProvider(KnownInstants.Epoch);
            var api = RemoteSindri.Client(http, new InMemoryLinkSecrets(new FakeStepGate()), ComputerId.Create("studio").Value, clock);
            var tab = new NeedsYouViewModel(api, static () => RemoteSindri.Address(5000), new FakeAppLock(), clock);
            sindri.On("GET /sindri/decisions", $$"""{"decisions":[],"empty":null,"asOf":{{AsOf}}}""");
            sindri.On("GET /sindri/needs-you", $$"""{"rows":[{{Asked("first")}},{{Asked("second")}}],"empty":null,"asOf":{{AsOf}}}""");
            await tab.Load().ConfigureAwait(true);
            var view = new PhoneView();
            view.Slot.Content = new NeedsYouView { DataContext = tab };
            var window = new Window { Width = Closed, Height = 678, Content = view };
            window.Show();
            Dispatcher.UIThread.RunJobs();
            Resize(window, width);
            Dispatcher.UIThread.RunJobs();
            body(window);
            window.Close();
            return true;
        },
        TestContext.Current.CancellationToken);
}
