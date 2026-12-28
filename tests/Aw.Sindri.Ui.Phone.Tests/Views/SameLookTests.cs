using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.iOS.Host.Fixtures;
using Aw.Sindri.Ui.Phone.Theme;
using Aw.Sindri.Ui.Phone.Views;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>The same thing looks the same on every page: a card's padding and edge, a page's inset and gaps, and a row in a card.</summary>
[Trait("Lane", "integration")]
public sealed class SameLookTests
{
    // iOS's body at its largest setting over its default
    private const double Largest = 53d / 17;

    // A card's padding and its border of one point.
    private const double CardText = 12 + 1;

    private static readonly string[] _textCards = ["1c-computers-tap-note", "7-needs-you", "10-usage", "L4b-notifications-refused"];

    private static readonly string[] _pages = ["1c-computers-tap-note", "7-needs-you", "10-usage", "L3-lock-settings", "L4-notifications", "11-remove"];

    public static MatrixTheoryData<string, double> TextCards => new(_textCards, [1, Largest]);

    public static MatrixTheoryData<string, double> Pages => new(_pages, [1, Largest]);

    public static MatrixTheoryData<string, double> RowCards => new(["L3-lock-settings", "L4-notifications", "11-remove"], [1, Largest]);

    [Theory]
    [MemberData(nameof(TextCards))]
    public Task Words_in_a_card_stand_as_far_in_on_every_page(string name, double text) => Shown(name, text, static window =>
    {
        var card = Cards(window)[0];
        var words = card.GetVisualDescendants().OfType<TextBlock>().First(static t => t is { IsEffectivelyVisible: true, Text.Length: > 0 });
        var at = words.TranslatePoint(default, card)!.Value;

        Assert.Equal(CardText, at.X, 0.5);
        Assert.Equal(CardText, at.Y, 0.5);
    });

    [Theory]
    [MemberData(nameof(Pages))]
    public Task A_page_keeps_its_cards_the_same_way_from_both_edges(string name, double text) => Shown(name, text, static window =>
    {
        var card = Cards(window)[0];
        var left = card.TranslatePoint(default, window)!.Value.X;

        Assert.Equal(16, left, 0.5);
        Assert.Equal(16, window.Bounds.Width - left - card.Bounds.Width, 0.5);
    });

    [Theory]
    [InlineData(1)]
    [InlineData(Largest)]
    public Task Two_cards_stand_as_far_apart_on_every_page(double text) => OnUi(() =>
    {
        // the computers' page has buttons between its later cards, so only its first two are neighbours
        foreach (var (name, all) in ((string, bool)[])[("1c-computers-tap-note", false), ("7b-needs-you-choices", true), ("10-usage", true)])
        {
            With(name, text, window =>
            {
                var cards = Cards(window);
                for (var i = 1; i < (all ? cards.Count : 2); i++)
                {
                    var end = cards[i - 1].TranslatePoint(default, window)!.Value.Y + cards[i - 1].Bounds.Height;

                    Assert.Equal(12, cards[i].TranslatePoint(default, window)!.Value.Y - end, 0.5);
                }
            });
        }
    });

    [Theory]
    [MemberData(nameof(RowCards))]
    public Task A_row_in_a_card_starts_at_the_same_place_on_every_page(string name, double text) => Shown(name, text, static window =>
    {
        var card = Cards(window)[0];
        var row = card.GetVisualDescendants().OfType<Grid>().First(static g => g.ColumnDefinitions.Count > 1 && g.TemplatedParent is null);
        var at = row.TranslatePoint(default, card)!.Value;

        Assert.Equal(16 + 1, at.X, 0.5);
        Assert.Equal(8 + 1, at.Y, 0.5);
    });

    [Theory]
    [InlineData(1)]
    [InlineData(Largest)]
    public Task A_row_of_a_split_list_has_its_bottom_line_in_the_colour_of_a_card_s_edge(double text) => OnUi(() => With("7b-needs-you-choices", text, static window =>
    {
        var row = window.GetVisualDescendants().OfType<PickList>().Single(static l => l.IsEffectivelyVisible)
            .GetVisualDescendants().OfType<Button>().First(static b => b.Classes.Contains("row") && !b.Classes.Contains("on"));
        var card = Cards(window)[0];

        Assert.Equal(new Thickness(0, 0, 0, 1), row.BorderThickness);
        Assert.Equal(Colour(card.BorderBrush), Colour(row.BorderBrush));
    }, width: 866));

    private static Color Colour(IBrush? brush) => Assert.IsType<ISolidColorBrush>(brush, exactMatch: false).Color;

    private static List<Border> Cards(Window window) => [.. window.GetVisualDescendants().OfType<Border>()
        .Where(static b => b.Classes.Contains("phone-card") && b.IsEffectivelyVisible && b.Bounds.Height > 0)
        .OrderBy(b => b.TranslatePoint(default, window)!.Value.Y)];

    private static void With(string name, double text, Action<Window> body, double width = 381)
    {
        // why: the session's app is PhoneApp, set by TestAppBuilder
        var resources = Application.Current!.Resources;
        PhoneTextScale.Apply(resources, text);
        try
        {
            var view = new PhoneView();
            view.Slot.Content = PhoneFixtures.Make(name);
            var window = new Window { Width = width, Height = 678, Content = view };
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

    private static Task OnUi(Action body) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(SameLookTests).Assembly).Dispatch(body, TestContext.Current.CancellationToken);
}
