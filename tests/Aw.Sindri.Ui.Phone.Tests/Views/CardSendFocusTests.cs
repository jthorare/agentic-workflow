using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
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

/// <summary>A box that takes the focus while the keyboard is up is brought above it, its button included (issue 6844).</summary>
[Trait("Lane", "integration")]
public sealed class CardSendFocusTests
{
    private const double Largest = 53d / 17;
    private const double Width = 381;
    private const double Height = 678;
    private const double Keys = 304;
    private const string AsOf = """{"cursor":1,"ledgerHead":1,"projectedAt":null,"rebuilding":false,"stalled":false}""";

    private static readonly string _draft = string.Join(
        ' ', Enumerable.Range(1, 30).Select(static n => string.Create(CultureInfo.InvariantCulture, $"Sentence {n} of the draft.")));

    [Fact]
    public Task A_second_questions_box_tapped_with_the_keyboard_up_shows_its_button() => OnUi(async () =>
    {
        var sindri = new CannedSindri();
        using var http = new HttpClient(sindri);
        var clock = new FakeTimeProvider(KnownInstants.Epoch);
        var api = RemoteSindri.Client(http, new InMemoryLinkSecrets(new FakeStepGate()), ComputerId.Create("studio").Value, clock);
        var tab = new NeedsYouViewModel(api, static () => RemoteSindri.Address(5000), new FakeAppLock(), clock);
        sindri.On("GET /sindri/decisions", $$"""{"decisions":[],"empty":null,"asOf":{{AsOf}}}""");
        sindri.On("GET /sindri/needs-you", $$"""{"rows":[{{Asked("first")}},{{Asked("second")}}],"empty":null,"asOf":{{AsOf}}}""");
        await tab.Load();

        // why: the room that Home's title and the computer's row take above the questions
        var (window, view) = Shown(new NeedsYouView { DataContext = tab, Margin = new Thickness(0, 180, 0, 0) });
        var boxes = window.GetVisualDescendants().OfType<TextBox>().Where(static b => b.IsEffectivelyVisible).ToList();
        Assert.Equal(2, boxes.Count);
        var (first, second) = (boxes[0], boxes[1]);
        var own = first.MaxHeight;
        first.Text = second.Text = _draft;
        Assert.True(first.Focus());
        view.Fit(default, Keys);
        Dispatcher.UIThread.RunJobs();
        Assert.True(first.MaxHeight < own, "with the keyboard up the first box is lower");

        Assert.True(second.Focus());
        Dispatcher.UIThread.RunJobs();

        AssertAboveKeyboard(window, second, "Send answer");
        Assert.Equal(own, first.MaxHeight);
        window.Close();
    });

    [Fact]
    public Task A_box_of_a_page_just_opened_is_shown_when_it_takes_the_focus() => OnUi(() =>
    {
        var (window, view) = Shown(new TextBox { Classes = { "phone" } });
        Assert.True(window.GetVisualDescendants().OfType<TextBox>().Single().Focus());
        view.Fit(default, Keys);
        Dispatcher.UIThread.RunJobs();

        view.Slot.Content = PhoneFixtures.Make("6c-card");
        Dispatcher.UIThread.RunJobs();
        var box = Reply(window);
        Assert.True(box.Focus());
        Dispatcher.UIThread.RunJobs();

        AssertAboveKeyboard(window, box, "Send");
        window.Close();
        return Task.CompletedTask;
    });

    [Fact]
    public Task A_tap_that_moves_the_cursor_in_the_same_box_leaves_the_page() => OnUi(() =>
    {
        var (window, view) = Shown(PhoneFixtures.Make("6c-card"));
        var box = Reply(window);
        Assert.True(box.Focus());
        box.Text = _draft;
        view.Fit(default, Keys);
        Dispatcher.UIThread.RunJobs();
        var page = box.GetVisualAncestors().OfType<ScrollViewer>().First();

        // by hand, far enough that showing the box again would move the page
        page.Offset = new Vector(0, page.Offset.Y - 30);
        Dispatcher.UIThread.RunJobs();
        var stood = page.Offset;

        Fingers.Draw(window);
        var at = box.TranslatePoint(new Point(40, 20), window)!.Value;
        window.MouseDown(at, MouseButton.Left);
        window.MouseUp(at, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();

        Assert.True(box.IsFocused, "the tap was on the box");
        Assert.Equal(stood, page.Offset);
        window.Close();
        return Task.CompletedTask;
    });

    private static string Asked(string key) =>
        $$"""{"id":"question:release@3:{{key}}:ask","kind":"question","label":"workflow","subject":null,"item":null,"title":"Which port for {{key}}?","reason":"The workflow release asks.","repo":null,"urgency":"colour","since":"2026-01-01T00:00:00Z","recordedOnly":false,"notice":null,"answerKind":"text","primaryAction":null,"actions":[],"cli":"x","takesText":true,"choices":[]}""";

    private static TextBox Reply(Window window) => window.GetVisualDescendants().OfType<TextBox>()
        .Single(static b => string.Equals(AutomationProperties.GetName(b), "Reply to the agent", StringComparison.Ordinal));

    private static (Window Window, PhoneView View) Shown(object content)
    {
        var view = new PhoneView();
        view.Slot.Content = content;
        var window = new Window { Width = Width, Height = Height, Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return (window, view);
    }

    private static void AssertAboveKeyboard(Window window, TextBox box, string label)
    {
        var send = box.GetVisualAncestors().OfType<Control>().SelectMany(static a => a.GetVisualChildren().OfType<Button>())
            .First(b => string.Equals(b.Content as string, label, StringComparison.Ordinal));
        var page = box.GetVisualAncestors().OfType<ScrollViewer>().First();
        var (top, edge) = (page.TranslatePoint(default, window)!.Value.Y, Height - Keys);
        var (from, to) = (send.TranslatePoint(default, window)!.Value.Y, send.TranslatePoint(new Point(0, send.Bounds.Height), window)!.Value.Y);
        Assert.True(
            from >= top - 0.5 && to <= edge + 0.5,
            string.Create(CultureInfo.InvariantCulture, $"page {top:0} to keyboard {edge:0}, {label} {from:0}-{to:0}"));
    }

    private static Task<bool> OnUi(Func<Task> body) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(CardSendFocusTests).Assembly).Dispatch(
        async () =>
        {
            // why: the session's app is PhoneApp, set by TestAppBuilder
            var resources = Application.Current!.Resources;
            PhoneTextScale.Apply(resources, Largest);
            try
            {
                await body().ConfigureAwait(true);
                return true;
            }
            finally
            {
                PhoneTextScale.Apply(resources, 1);
            }
        },
        TestContext.Current.CancellationToken);
}
