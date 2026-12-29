using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.iOS.Host.Fixtures;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.Theme;
using Aw.Sindri.Ui.Phone.Views;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>One action has one word, and a row that leads on has one arrow.</summary>
[Trait("Lane", "integration")]
public sealed class SameWordsTests
{
    // iOS's body at its largest setting over its default
    private const double Largest = 53d / 17;

    [Theory]
    [InlineData("7-needs-you")]
    [InlineData("10-usage")]
    [InlineData("6-home")]
    public Task A_list_that_could_not_be_read_offers_to_try_again(string name) => Shown(name, 1, static window =>
    {
        var words = window.GetVisualDescendants().OfType<Button>().Select(static b => b.Content as string).ToList();

        Assert.Contains("Try again", words, StringComparer.Ordinal);
        Assert.DoesNotContain("Retry", words, StringComparer.Ordinal);
    });

    [Theory]
    [InlineData(1)]
    [InlineData(Largest)]
    public Task A_row_that_leads_on_has_the_same_arrow_on_Computers_and_Start(double text) => OnUi(() =>
    {
        var computers = default((object? Data, Color Stroke, Size Size));
        With("1-computers", text, window => computers = Arrow(window));
        With("9-start", text, window => Assert.Equal(computers, Arrow(window)));
    });

    [Theory]
    [InlineData(1)]
    [InlineData(Largest)]
    public Task A_tapped_note_with_no_target_shows_on_the_computers(double text) => Shown("1c-computers-tap-note", text, static window =>
        Assert.Contains(
            window.GetVisualDescendants().OfType<TextBlock>(),
            static t => t.IsEffectivelyVisible && string.Equals(t.Text, "Can't reach studio-mac. Tap it to try again.", StringComparison.Ordinal)));

    [Fact]
    public Task The_three_buttons_on_a_session_s_row_fade_when_pressed() => WallScreen.OnUi(1, static async () =>
    {
        using var wall = await WallScreen.Show(40, 381);
        var chat = wall.Window.GetVisualDescendants().OfType<Button>().First(static b => b.IsEffectivelyVisible && AutomationProperties.GetName(b)?.StartsWith("Chat with ", StringComparison.Ordinal) == true);

        foreach (var button in (Button[])[chat, wall.Buttons("Type")[0], wall.Buttons("Fit to phone")[0]])
        {
            ((IPseudoClasses)button.Classes).Set(":pressed", value: true);
            Dispatcher.UIThread.RunJobs();

            Assert.Equal(0.7, button.Opacity, 0.001);
        }
    });

    // why: beside its button at the largest text, the sentence had a column of one word
    [Theory]
    [InlineData(1)]
    [InlineData(Largest)]
    public Task A_read_that_failed_keeps_room_for_its_sentence(double text) => Shown("7h-needs-you-not-read-again", text, window =>
    {
        var sentence = window.GetVisualDescendants().OfType<TextBlock>().Single(static t => t.IsEffectivelyVisible && string.Equals(t.Text, "Sindri didn't answer. Check that it runs on your computer.", StringComparison.Ordinal));
        var button = window.GetVisualDescendants().OfType<Button>().Single(static b => b.IsEffectivelyVisible && string.Equals(b.Content as string, "Try again", StringComparison.Ordinal));

        Assert.True(sentence.Bounds.Width >= 160, string.Create(System.Globalization.CultureInfo.InvariantCulture, $"the sentence has {sentence.Bounds.Width}"));
        if (text >= Largest)
        {
            Assert.True(button.TranslatePoint(default, window)!.Value.Y >= sentence.TranslatePoint(default, window)!.Value.Y + sentence.Bounds.Height);
        }
    });

    // every row of a page draws the one arrow, so the page has one of each
    private static (object? Data, Color Stroke, Size Size) Arrow(Window window) => Assert.Single(window.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Path>()
        .Where(static p => p.Classes.Contains("chevron") && !p.Classes.Contains("open") && p.IsEffectivelyVisible)
        .Select(static p => ((object?)p.Data, Assert.IsType<ISolidColorBrush>(p.Stroke, exactMatch: false).Color, p.Bounds.Size))
        .Distinct());

    private static void With(string name, double text, Action<Window> body)
    {
        // why: the session's app is PhoneApp, set by TestAppBuilder
        var resources = Application.Current!.Resources;
        PhoneTextScale.Apply(resources, text);
        try
        {
            var view = new PhoneView();
            view.Slot.Content = PhoneFixtures.Make(name);
            var window = new Window { Width = 381, Height = 678, Content = view };
            window.Show();
            try
            {
                Dispatcher.UIThread.RunJobs();
                body(window);
            }
            finally
            {
                window.Close();
            }
        }
        finally
        {
            PhoneTextScale.Apply(resources, 1);
        }
    }

    private static Task Shown(string name, double text, Action<Window> body) => OnUi(() => With(name, text, body));

    private static Task OnUi(Action body) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(SameWordsTests).Assembly).Dispatch(body, TestContext.Current.CancellationToken);
}
