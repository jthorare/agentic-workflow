using System.Globalization;
using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Headless;
using Avalonia.Layout;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.iOS.Host.Fixtures;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.Views;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>A finger that stops a rolling list presses nothing (issue 6938); every other touch works as always.</summary>
[Trait("Lane", "integration")]
public sealed partial class StopRollTests
{
    // a card of the boards, and a button that answers at once, on the closed and the open phone
    [Theory]
    [InlineData("6b-boards-left-behind", "row", 381, 678)]
    [InlineData("6b-boards-left-behind", "row", 866, 669)]
    [InlineData("7b-needs-you-choices", "small", 381, 678)]
    [InlineData("7b-needs-you-choices", "small", 866, 669)]
    public Task On_a_real_page_the_stopping_touch_presses_nothing(string fixture, string kind, double width, double height) => OnUi(() =>
    {
        using var phone = new Phone(PhoneFixtures.Make(fixture), width, height);
        List<Button> Found() => [.. phone.Window.GetVisualDescendants().OfType<Button>()
            .Where(b => b.IsEffectivelyVisible && b.IsEffectivelyEnabled && b.Classes.Contains(kind))];

        var roller = Found()[0].FindAncestorOfType<ScrollContentPresenter>()!;

        // why: the sample board and questions are too few to scroll, and a list with no room ends its coast at once
        roller.Child!.Margin += new Thickness(0, 0, 0, 2000);
        Fingers.Draw(phone.Window);

        using var coast = new Coast(roller, moves: 3);

        // a page with no room to scroll ends the coast at once, and would prove nothing
        Assert.Equal(0, coast.Ended);

        // one that the finger can reach now that the list has moved
        var button = Found().First(b => phone.Window.GetVisualAt(Fingers.Middle(phone.Window, b)) is { } hit && b.IsVisualAncestorOf(hit));
        phone.Touch(button);

        Assert.Equal((0, false), (phone.Clicks, button.Classes.Contains(":pressed")));

        phone.Touch(button);

        Assert.Equal(1, phone.Clicks);
    });

    [Theory]
    [InlineData(381)]
    [InlineData(866)]
    public Task The_stopping_touch_lights_no_button_and_clicks_none(double width) => OnUi(() =>
    {
        using var phone = Lists(width);
        var button = phone.Button("left 2");

        using var coast = new Coast(Phone.Roller(button));
        var spot = Fingers.Middle(phone.Window, button);
        var finger = phone.Window.TouchBegin(spot);
        Dispatcher.UIThread.RunJobs();

        Assert.False(button.IsPressed);

        phone.Window.TouchEnd(finger, spot);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal((0, 1), (phone.Clicks, coast.Ended));
    });

    [Fact]
    public Task A_touch_on_a_list_that_stands_is_never_swallowed() => OnUi(() =>
    {
        using var phone = Lists(381);
        var button = phone.Button("left 2");
        var scroller = button.FindAncestorOfType<ScrollViewer>()!;

        // the app itself scrolls, as the chat does when a message comes
        scroller.Offset = new Vector(0, 40);
        Fingers.Draw(phone.Window);
        phone.Touch(button);

        Assert.Equal(1, phone.Clicks);
    });

    // why: under 30 points a second a person takes the list to stand; this one left the finger at 500 and is two seconds old
    [Fact]
    public Task A_list_that_only_creeps_takes_the_touch_as_any_other() => OnUi(() =>
    {
        var clock = new FakeTimeProvider();
        var real = CoastGuard.Clock;
        CoastGuard.Clock = clock;
        try
        {
            using var phone = Lists(381);
            var button = phone.Button("left 2");

            using var coast = new Coast(Phone.Roller(button));
            clock.Advance(TimeSpan.FromSeconds(2));
            phone.Touch(button);

            Assert.Equal(1, phone.Clicks);
        }
        finally
        {
            CoastGuard.Clock = real;
        }
    });

    [Fact]
    public Task A_coast_that_reached_the_end_of_the_list_swallows_nothing() => OnUi(() =>
    {
        using var phone = Lists(381);
        var scroller = phone.Button("left 2").FindAncestorOfType<ScrollViewer>()!;
        using var coast = new Coast(scroller.FindDescendantOfType<ScrollContentPresenter>()!);
        scroller.Offset = new Vector(0, scroller.Extent.Height);
        for (var frame = 0; coast.Ended == 0; frame++)
        {
            Assert.True(frame < 5000, "the coast never ended");
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Dispatcher.UIThread.RunJobs();
        }

        Fingers.Draw(phone.Window);
        phone.Touch(phone.Button("left 39"));

        Assert.Equal(1, phone.Clicks);
    });

    // the open phone: the list rolls on the left, and the touch is on the right; and a page that is gone swallows nothing
    [Fact]
    public Task A_list_that_rolls_beside_the_touch_does_not_swallow_it() => OnUi(() =>
    {
        using var phone = Lists(866);
        using var coast = new Coast(Phone.Roller(phone.Button("left 2")));

        phone.Touch(phone.Button("right 2"));

        Assert.Equal(1, phone.Clicks);

        var next = new Button { Content = "next page", Height = 60 };
        phone.View.Slot.Content = next;
        Fingers.Draw(phone.Window);
        phone.Touch(next);

        Assert.Equal(2, phone.Clicks);
    });

    [Fact]
    public Task A_card_in_a_rolling_row_of_columns_takes_no_press() => OnUi(() =>
    {
        var card = new Button { Content = "card", Width = 200, Height = 60 };
        var column = new ScrollViewer { Width = 300, Content = new StackPanel { Children = { card, new Border { Height = 2000 } } } };
        var row = new ScrollViewer
        {
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
            Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { column, new Border { Width = 2000 } } },
        };
        using var phone = new Phone(row, 381, 600);
        var columns = row.GetVisualDescendants().OfType<ScrollContentPresenter>().First();

        using var coast = new Coast(columns, step: -2, moves: 8, sideways: true);
        phone.Touch(card);

        Assert.Equal(0, phone.Clicks);
    });

    [Theory]
    [InlineData(381)]
    [InlineData(866)]
    public Task A_flick_that_begins_with_the_stopping_touch_rolls_the_list_on(double width) => OnUi(() =>
    {
        using var phone = Lists(width);
        var button = phone.Button("left 4");
        var scroller = button.FindAncestorOfType<ScrollViewer>()!;
        using var coast = new Coast(Phone.Roller(button));
        var before = scroller.Offset.Y;

        Fingers.Swipe(phone.Window, Fingers.Middle(phone.Window, button), new Vector(0, -200));

        Assert.True(scroller.Offset.Y > before + 100, string.Create(CultureInfo.InvariantCulture, $"from {before} only to {scroller.Offset.Y}"));
        Assert.Equal(0, phone.Clicks);
    });

    // why: a screen reader's press is no touch
    [Fact]
    public Task A_screen_readers_press_works_while_the_list_rolls() => OnUi(() =>
    {
        using var phone = Lists(381);
        var button = phone.Button("left 2");
        using var coast = new Coast(Phone.Roller(button));

        ((IInvokeProvider)ControlAutomationPeer.CreatePeerForElement(button)).Invoke();
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(1, phone.Clicks);
    });
}
