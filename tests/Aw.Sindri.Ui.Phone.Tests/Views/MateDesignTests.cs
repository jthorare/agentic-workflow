using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.iOS.Host.Fixtures;
using Aw.Sindri.Ui.Phone.Mate;
using Aw.Sindri.Ui.Phone.Views;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>What a message or a card on the Mate tab says, and which button asks to be tapped (issue 6138).</summary>
[Trait("Lane", "integration")]
public sealed class MateDesignTests
{
    private const string Page = "https://example.com/acme/shop/pull/88";

    [Fact]
    public Task A_link_says_what_it_opens_and_a_screen_reader_gets_the_address() => OnUi(() =>
    {
        var window = Open("9-mate");

        var link = Assert.Single(Buttons(window), static b => string.Equals(AutomationProperties.GetName(b), Page, StringComparison.Ordinal));

        Assert.Equal("Open pull request 88", Assert.Single(link.GetVisualDescendants().OfType<TextBlock>()).Text);
        window.Close();
    });

    [Theory]
    [InlineData("See https://github.com/acme/shop/pull/7.", "Open pull request 7")]
    [InlineData("See https://example.com/docs/setup?step=2", "Open example.com")]
    [InlineData("See https://example.com/pull/latest", "Open example.com")]
    public void A_link_has_a_short_label(string text, string label) => Assert.Equal(label, Assert.Single(MateChatWords.LinksIn(text)).Label);

    // why: two buttons with the same words would leave nothing to choose by
    [Fact]
    public void Links_that_would_read_the_same_show_their_addresses() =>
        Assert.Equal(
            ["https://example.com/a", "https://example.com/b", "Open example.org"],
            MateChatWords.LinksIn("https://example.com/a https://example.com/b https://example.org/c").Select(static l => l.Label),
            StringComparer.Ordinal);

    [Fact]
    public Task A_message_that_may_not_have_arrived_says_so_in_the_colour_that_asks_you() => OnUi(() =>
    {
        var window = Open("9f-mate-not-arrived");
        var captions = window.GetVisualDescendants().OfType<TextBlock>().Where(static t => t.FindAncestorOfType<MateChatView>() is not null && t.Classes.Contains("phone-caption") && t.DataContext is MateBubble && t.IsEffectivelyVisible).ToList();

        var lost = Assert.Single(captions, static t => t.Text?.Contains("May not have arrived", StringComparison.Ordinal) == true);

        Assert.Equal(Token(window, "Brush.Attention"), Colour(lost.Foreground));
        Assert.All(captions.Where(t => t != lost), t => Assert.Equal(Token(window, "Brush.InkSubtle"), Colour(t.Foreground)));
        window.Close();
    });

    [Fact]
    public Task The_time_of_your_own_message_stands_under_its_right_edge() => OnUi(() =>
    {
        var window = Open("9-mate");
        var times = window.GetVisualDescendants().OfType<TextBlock>().Where(static t => t.DataContext is MateBubble && t.Classes.Contains("phone-caption") && t.IsEffectivelyVisible).ToList();

        Assert.All(times, static t => Assert.Equal(((MateBubble)t.DataContext!).IsYours ? TextAlignment.Right : TextAlignment.Start, t.TextAlignment));
        window.Close();
    });

    [Fact]
    public Task A_question_of_the_Mate_looks_like_one_that_waits_for_you() => OnUi(() =>
    {
        var window = Open("9e-mate-asks");

        var card = Assert.Single(window.GetVisualDescendants().OfType<Border>(), static b => b.Classes.Contains("asking") && b.IsEffectivelyVisible);

        Assert.Equal((Token(window, "Brush.Attention"), Token(window, "Brush.AttentionSoft")), (Colour(card.BorderBrush), Colour(card.Background)));
        window.Close();
    });

    [Theory]
    [InlineData("9e-mate-asks", "Open terminal")]
    [InlineData("9h-mate-stopped", "Start the Mate")]
    [InlineData("9i-mate-no-chat", "Terminal")]
    [InlineData("9b-mate-restart", "Keep it")]
    [InlineData("9m-mate-start", "Not now")]
    public Task One_button_is_filled(string fixture, string words) => OnUi(() =>
    {
        var window = Open(fixture);

        Assert.Equal([words], Filled(window));
        window.Close();
    });

    // why: the question above and the Mate's own one must not both ask for the tap
    [Theory]
    [InlineData("9e-mate-asks")]
    [InlineData("9i-mate-no-chat")]
    public Task A_restart_question_keeps_the_only_filled_button(string fixture) => OnUi(() =>
    {
        var window = Open(fixture);
        var tab = Tab(window);

        tab.Mate.Act.Execute(parameter: null);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(["Keep it"], Filled(window));
        window.Close();
    });

    [Fact]
    public Task Without_a_chat_there_is_no_box_and_no_Send() => OnUi(() =>
    {
        var window = Open("9i-mate-no-chat");

        Assert.DoesNotContain(window.GetVisualDescendants().OfType<TextBox>(), static b => b.IsEffectivelyVisible);
        Assert.DoesNotContain(Buttons(window), static b => Equals(b.Content, "Send"));
        window.Close();
    });

    [Theory]
    [InlineData(381, 678)]
    [InlineData(866, 669)]
    public Task A_stopped_Mate_with_nothing_said_is_one_title_one_sentence_and_one_button_in_the_middle(double width, double height) => OnUi(() =>
    {
        var window = Open("9h-mate-stopped", width, height);
        var texts = window.GetVisualDescendants().OfType<TextBlock>().Where(static t => t.FindAncestorOfType<PhoneMateView>() is not null && t.FindAncestorOfType<Button>() is null && t.IsEffectivelyVisible).Select(static t => t.Text);
        var start = Assert.Single(Buttons(window), static b => Equals(b.Content, "Start the Mate"));
        var page = start.FindAncestorOfType<PhoneMateView>()!;
        var middle = start.TranslatePoint(new Point(start.Bounds.Width / 2, start.Bounds.Height / 2), page)!.Value;

        Assert.Equal(["The Mate isn't running", "Start it to chat with it here."], texts, StringComparer.Ordinal);
        Assert.InRange(middle.X, (page.Bounds.Width / 2) - 2, (page.Bounds.Width / 2) + 2);
        Assert.InRange(middle.Y, page.Bounds.Height * 0.35, page.Bounds.Height * 0.7);
        Assert.DoesNotContain(window.GetVisualDescendants().OfType<TextBox>(), static b => b.IsEffectivelyVisible);
        window.Close();
    });

    private static List<string> Filled(Window window) =>
        [.. Buttons(window).Where(static b => b.Classes.Contains("primary") && b.IsEffectivelyEnabled).Select(static b => b.Content as string ?? string.Empty)];

    private static IEnumerable<Button> Buttons(Window window) => window.GetVisualDescendants().OfType<Button>().Where(static b => b.IsEffectivelyVisible);

    private static MateTab Tab(Window window) => (MateTab)window.GetVisualDescendants().OfType<PhoneMateView>().Single().DataContext!;

    private static Color Token(Window window, string key)
    {
        Assert.True(window.TryFindResource(key, window.ActualThemeVariant, out var brush));
        return Colour(brush as IBrush);
    }

    private static Color Colour(IBrush? brush) => Assert.IsType<ISolidColorBrush>(brush, exactMatch: false).Color;

    private static Window Open(string fixture, double width = 381, double height = 678)
    {
        var view = new PhoneView();
        view.Slot.Content = PhoneFixtures.Make(fixture);
        var window = new Window { Width = width, Height = height, Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    private static Task OnUi(Action body) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(MateDesignTests).Assembly).Dispatch(body, TestContext.Current.CancellationToken);
}
