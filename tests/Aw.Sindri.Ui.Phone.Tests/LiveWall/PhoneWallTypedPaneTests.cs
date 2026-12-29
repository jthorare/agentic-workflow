using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.Phone.Tests.Support;

namespace Aw.Sindri.Ui.Phone.Tests.LiveWall;

/// <summary>What is typed, armed or asked in one pane never reaches the other, however the person got there.</summary>
[Trait("Lane", "integration")]
public sealed class PhoneWallTypedPaneTests
{
    [Fact]
    public Task A_fold_while_typing_in_the_right_pane_keeps_the_keyboard_there_and_dials_it_once() => WallScreen.OnUi(1, async () =>
    {
        using var wall = await WallScreen.Show(40, 866);
        Tap(wall, wall.Buttons("Type")[1]);
        var box = wall.Window.FocusManager!.GetFocusedElement();
        _ = Assert.IsType<TextBox>(box, exactMatch: false);

        foreach (var width in (int[])[381, 866])
        {
            await wall.Resize(width);
            Assert.Same(box, wall.Window.FocusManager.GetFocusedElement());
        }

        wall.Window.KeyTextInput("x");
        Dispatcher.UIThread.RunJobs();

        Assert.Empty(wall.Computers["a"].Sent);
        Assert.Equal(["""{"t":"key","text":"x"}"""], wall.Computers["b"].Sent, StringComparer.Ordinal);
        _ = Assert.Single(wall.Computers["b"].Opened);
    });

    // why: VoiceOver presses a pill without a touch, so the pill takes no focus
    [Fact]
    public Task A_pane_picked_without_a_touch_leaves_the_keyboard_on_no_other_pane() => WallScreen.OnUi(1, async () =>
    {
        using var wall = await WallScreen.Show(40, 866);
        Tap(wall, wall.Buttons("Type")[0]);

        var pill = wall.Window.GetVisualDescendants().OfType<Button>().Last(static b => b.Classes.Contains("pill"));
        pill.Command!.Execute(pill.CommandParameter);
        Dispatcher.UIThread.RunJobs();
        wall.Window.KeyTextInput("x");
        Dispatcher.UIThread.RunJobs();

        Assert.Empty(wall.Computers["a"].Sent);
    });

    [Fact]
    public Task Ctrl_armed_on_one_pane_leaves_the_other_s_letter_plain() => WallScreen.OnUi(1, async () =>
    {
        using var wall = await WallScreen.Show(40, 866);
        Tap(wall, wall.Buttons("Type")[0]);
        Tap(wall, Assert.Single(wall.Buttons("Ctrl")));

        Tap(wall, Assert.Single(wall.Buttons("Type")));
        wall.Window.KeyTextInput("c");
        Dispatcher.UIThread.RunJobs();

        Assert.Empty(wall.Computers["a"].Sent);
        Assert.Equal(["""{"t":"key","text":"c"}"""], wall.Computers["b"].Sent, StringComparer.Ordinal);
    });

    [Fact]
    public Task A_paste_question_stays_with_the_pane_that_asked() => WallScreen.OnUi(1, async () =>
    {
        using var wall = await WallScreen.Show(40, 866);
        Tap(wall, wall.Buttons("Type")[0]);
        wall.Window.KeyTextInput("one\ntwo\n");
        Dispatcher.UIThread.RunJobs();

        Tap(wall, Assert.Single(wall.Buttons("Type")));
        var yes = Assert.Single(wall.Buttons("Paste the lines"));
        Assert.True(wall.Area(yes).Right <= 433.5, "the question left its own pane");
        Tap(wall, yes);

        Assert.Empty(wall.Computers["b"].Sent);
        Assert.Contains("one", Assert.Single(wall.Computers["a"].Sent), StringComparison.Ordinal);
    });

    [Theory]
    [InlineData(381)]
    [InlineData(866)]
    public Task A_screen_reader_hears_which_session_gets_the_keys(int width) => WallScreen.OnUi(1, async () =>
    {
        using var wall = await WallScreen.Show(40, width);
        Assert.Equal("Sends to the sample session a with a long name", Said(wall));

        var pill = wall.Window.GetVisualDescendants().OfType<Button>().Last(static b => b.Classes.Contains("pill"));
        pill.Command!.Execute(pill.CommandParameter);
        await wall.Settle();

        Assert.Equal("Sends to the sample session b with a long name", Said(wall));
    });

    private static string? Said(WallScreen wall) => AutomationProperties.GetHelpText(Assert.Single(wall.Buttons("Up")));

    private static void Tap(WallScreen wall, Control control)
    {
        Fingers.Draw(wall.Window);
        var at = wall.Area(control).Center;
        wall.Window.TouchEnd(wall.Window.TouchBegin(at), at);
        Dispatcher.UIThread.RunJobs();
    }
}
