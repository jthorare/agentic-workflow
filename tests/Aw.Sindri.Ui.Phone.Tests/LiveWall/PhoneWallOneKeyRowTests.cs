using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.Phone.Layout;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Tests.Views;

namespace Aw.Sindri.Ui.Phone.Tests.LiveWall;

/// <summary>The open phone has one key row for its two terminals. It serves the one that is typed in, and no key reaches the other.</summary>
[Trait("Lane", "integration")]
public sealed class PhoneWallOneKeyRowTests
{
    private const string Up = """{"t":"key","key":"Up"}""";

    [Theory]
    [InlineData(1)]
    [InlineData(1.5)]
    public Task The_open_phone_shows_one_key_row_that_follows_the_typed_pane(double text) => WallScreen.OnUi(text, async () =>
    {
        using var wall = await WallScreen.Show(40, 866);
        var row = Row(wall);
        Assert.Equal((0, -1), Typed(wall));

        Press(wall);
        Assert.Equal((1, 0), Sent(wall));

        Tap(wall, wall.Buttons("Type")[1]);
        FrameFile.Save(wall.Window, "phone-one-key-row-" + (text > 1 ? "large" : "normal"));
        Assert.NotSame(row, Row(wall));
        Assert.Equal((1, 1), Typed(wall));
        Press(wall);
        Assert.Equal((1, 1), Sent(wall));

        Tap(wall, wall.Buttons("Type")[0]);
        Assert.Equal((0, 0), Typed(wall));
        Press(wall);
        Assert.Equal((2, 1), Sent(wall));
    });

    [Fact]
    public Task A_fold_and_an_unfold_keep_the_row_with_the_typed_pane() => WallScreen.OnUi(1, async () =>
    {
        using var wall = await WallScreen.Show(40, 866);
        Tap(wall, wall.Buttons("Type")[1]);

        await wall.Resize(381);
        _ = Assert.Single(wall.Panes());
        Press(wall);
        Assert.Equal((0, 1), Sent(wall));

        await wall.Resize(866);
        Assert.Equal(1, Typed(wall).Marked);
        Press(wall);
        Assert.Equal((0, 2), Sent(wall));
    });

    // why: the row moves with the pill, so the keyboard must not stay on the other pane
    [Fact]
    public Task Picking_a_session_s_pill_leaves_the_keyboard_on_no_other_pane() => WallScreen.OnUi(1, async () =>
    {
        using var wall = await WallScreen.Show(40, 866);
        Tap(wall, wall.Buttons("Type")[0]);

        Tap(wall, wall.Window.GetVisualDescendants().OfType<Button>().Last(static b => b.Classes.Contains("pill")));

        Assert.Equal((1, -1), Typed(wall));
        Press(wall);
        Assert.Equal((0, 1), Sent(wall));
    });

    [Theory]
    [InlineData(1)]
    [InlineData(1.5)]
    public Task A_swipe_on_the_shared_row_keeps_the_session(double text) => WallScreen.OnUi(text, async () =>
    {
        using var wall = await WallScreen.Show(40, 381);
        var row = Row(wall);
        var from = wall.Area(row).Center;

        var finger = wall.Window.TouchBegin(from);
        for (var step = 1; step <= 20; step++)
        {
            wall.Window.TouchMove(finger, from - new Point(5 * step, 0));
        }

        wall.Window.TouchEnd(finger, from - new Point(100, 0));
        Dispatcher.UIThread.RunJobs();

        Assert.Same(row, Row(wall));
        Assert.Equal((0, 0), Sent(wall));
    });

    private static KeyRow Row(WallScreen wall) => Assert.Single(wall.Window.GetVisualDescendants().OfType<KeyRow>(), static r => r.IsEffectivelyVisible);

    // which pane is marked, and which has the keyboard; -1 for none
    private static (int Marked, int Keyboard) Typed(WallScreen wall)
    {
        var panes = wall.Window.GetVisualDescendants().OfType<Border>().Where(static b => b.Classes.Contains("pane")).OrderBy(b => wall.Area(b).X).ToList();
        return (panes.FindIndex(static p => p.Classes.Contains("typed")), panes.FindIndex(static p => p.GetVisualDescendants().OfType<TextBox>().Any(static b => b.IsFocused)));
    }

    private static (int A, int B) Sent(WallScreen wall) =>
        (wall.Computers["a"].Sent.Count(static s => string.Equals(s, Up, StringComparison.Ordinal)), wall.Computers["b"].Sent.Count(static s => string.Equals(s, Up, StringComparison.Ordinal)));

    private static void Press(WallScreen wall) => Tap(wall, Assert.Single(wall.Buttons("Up")));

    // no wait for anything before the tap: a key goes where the row says at once
    private static void Tap(WallScreen wall, Control control)
    {
        var at = wall.Area(control).Center;
        wall.Window.TouchEnd(wall.Window.TouchBegin(at), at);
        Dispatcher.UIThread.RunJobs();
    }
}
