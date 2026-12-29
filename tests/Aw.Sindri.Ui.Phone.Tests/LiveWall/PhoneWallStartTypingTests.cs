using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Aw.Sindri.Ui.Phone.LiveWall;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.Views;

namespace Aw.Sindri.Ui.Phone.Tests.LiveWall;

/// <summary>The view tells the Wall that a pane has the keyboard, so a new agent is only offered.</summary>
[Trait("Lane", "integration")]
public sealed class PhoneWallStartTypingTests
{
    [Fact]
    public Task A_new_agent_waits_while_a_pane_has_the_keyboard() => WallScreen.OnUi(1, async () =>
    {
        using var screen = await WallScreen.Show(40, 381);
        var wall = (PhoneWallViewModel)((PhoneWallView)screen.Window.Content!).DataContext!;
        var type = Assert.Single(screen.Buttons("Type"));
        Fingers.Draw(screen.Window);
        var at = screen.Area(type).Center;
        screen.Window.TouchEnd(screen.Window.TouchBegin(at), at);
        Dispatcher.UIThread.RunJobs();
        _ = Assert.IsType<TextBox>(screen.Window.FocusManager!.GetFocusedElement(), exactMatch: false);

        wall.Follow("b");
        await screen.Read();

        Assert.Equal(PhoneWallViewModel.Ready, wall.StartedLine);
    });
}
