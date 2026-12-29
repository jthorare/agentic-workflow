using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Aw.Sindri.Ui.Phone.Chat;
using Aw.Sindri.Ui.Phone.Mate;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.Theme;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <content>What lands while something else happens, and what has to ask without a touch.</content>
public sealed partial class MateChatOlderViewTests
{
    // why: an idle Mate over a huge tool result answers no message, and no row ever asks for the older ones
    [Theory]
    [InlineData(Closed)]
    [InlineData(Open)]
    public Task An_empty_first_answer_that_comes_late_reads_the_older_ones(double width) => OnUi(() =>
    {
        var computer = new Computer(80) { Silent = true, Late = true };
        var (window, chat) = Show(width, computer);
        Assert.Empty(chat.Lines);

        computer.Answer();
        Dispatcher.UIThread.RunJobs();

        Assert.NotEmpty(chat.Lines);
        Assert.True(AtEnd(Scroll(window)));
        window.Close();
    });

    [Fact]
    public Task Short_pages_are_read_until_the_screen_is_full_and_no_further() => OnUi(() =>
    {
        var computer = new Computer(200, words: 0) { Size = 3 };
        var (window, chat) = Show(Open, computer);
        var scroll = Scroll(window);

        Assert.True(scroll.Extent.Height >= 2 * scroll.Viewport.Height);
        Assert.True(chat.Lines.Count < 100);
        Assert.True(AtEnd(scroll));
        window.Close();
    });

    // why: the keyboard takes height, as a shorter window does
    [Fact]
    public Task The_keyboard_opening_while_a_page_is_on_its_way_keeps_the_message() => OnUi(() => Lands(static window => window.Height = 360));

    [Fact]
    public Task A_bigger_text_size_while_a_page_is_on_its_way_keeps_the_message() => OnUi(() =>
    {
        try
        {
            Lands(static _ => PhoneTextScale.Apply(Application.Current!.Resources, 1.5));
        }
        finally
        {
            PhoneTextScale.Apply(Application.Current!.Resources, 1);
        }
    });

    [Fact]
    public Task A_coast_goes_on_when_the_page_comes() => Coasting(async () =>
    {
        var computer = new Computer(80) { Holds = true };
        var (window, chat) = Show(Closed, computer);
        ToTop(window);
        var scroll = Scroll(window);
        var finger = new TimedFinger();
        var talk = Talk(window);
        var (ended, coasting) = (0, false);
        talk.AddHandler(Avalonia.Input.InputElement.ScrollGestureInertiaStartingEvent, (_, _) => coasting = true, handledEventsToo: true);
        talk.AddHandler(Avalonia.Input.InputElement.ScrollGestureEndedEvent, (_, _) => ended++, handledEventsToo: true);
        talk.GestureRecognizers.Add(finger);

        // why: Avalonia gives no coast when 40 ms of real time pass between the last move and the lift: such a drag is made again
        for (var attempt = 0; !coasting && attempt < 50; attempt++)
        {
            scroll.Offset = new Vector(0, 900);
            ended = 0;
            Dispatcher.UIThread.RunJobs();
            finger.Drag(talk, [.. Enumerable.Range(1, 14).Select(static i => new Point(0, i * 16))]);
        }

        Assert.True(coasting, "no drag of 50 coasted");
        computer.Release();
        Dispatcher.UIThread.RunJobs();
        var landed = scroll.Offset.Y;

        // the count only ends a hang
        for (var frame = 0; ended == 0 && scroll.Offset.Y >= landed && frame < 5000; frame++)
        {
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(1, TestContext.Current.CancellationToken);
        }

        Assert.Equal(80, chat.Lines.Count);
        Assert.True(scroll.Offset.Y < landed, string.Create(CultureInfo.InvariantCulture, $"landed at {landed}, then {scroll.Offset.Y}, ended {ended}"));
        finger.Drag(talk, []);
        window.Close();
    });

    [Fact]
    public Task A_wheel_at_the_top_tries_a_failed_read_again() => OnUi(() =>
    {
        var computer = new Computer(80) { Fails = 1 };
        var (window, chat) = Show(Closed, computer);
        ToTop(window);
        Assert.Equal(ChatWords.OlderFailed, chat.OlderNote);

        Fingers.Draw(window);
        window.MouseWheel(Fingers.Middle(window, Scroll(window)), new Vector(0, 1));
        Dispatcher.UIThread.RunJobs();

        Assert.Equal((2, 80), (computer.Asked.Count, chat.Lines.Count));
        window.Close();
    });

    // why: the finger that stops a rolling list has its press marked handled, and a flick may begin with that very finger
    [Fact]
    public Task A_drag_whose_press_is_already_handled_tries_a_failed_read_again() => OnUi(() =>
    {
        var computer = new Computer(80) { Fails = 1 };
        var (window, chat) = Show(Closed, computer);
        ToTop(window);
        Assert.Equal(MateChatWords.OlderFailed, chat.OlderNote);
        window.AddHandler(InputElement.PointerPressedEvent, static (_, e) => e.Handled = true, RoutingStrategies.Tunnel);

        Fingers.Draw(window);
        Fingers.Swipe(window, Fingers.Middle(window, Scroll(window)), new Vector(0, 120));
        Dispatcher.UIThread.RunJobs();

        Assert.Equal((2, 80), (computer.Asked.Count, chat.Lines.Count));
        window.Close();
    });

    private static void Lands(Action<Window> change)
    {
        var computer = new Computer(100) { Holds = true };
        var (window, chat) = Show(Closed, computer);
        ToTop(window);
        var scroll = Scroll(window);
        scroll.Offset = new Vector(0, 200);
        Dispatcher.UIThread.RunJobs();
        var top = AtTop(window);

        change(window);
        Dispatcher.UIThread.RunJobs();
        computer.Release();
        Dispatcher.UIThread.RunJobs();

        Assert.Same(top, AtTop(window));
        Assert.Equal(100, chat.Lines.Count);
        window.Close();
    }

    private static Task<bool> Coasting(Func<Task> test) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(MateChatOlderViewTests).Assembly).Dispatch(
        async () =>
        {
            await test();
            return true;
        },
        TestContext.Current.CancellationToken);
}
