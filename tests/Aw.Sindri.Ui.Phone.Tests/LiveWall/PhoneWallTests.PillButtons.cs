using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.Phone.Views;

namespace Aw.Sindri.Ui.Phone.Tests.LiveWall;

/// <content>The pills as they are drawn and as they are kept.</content>
public sealed partial class PhoneWallTests
{
    [Fact]
    public Task The_button_of_pill_20_stays_over_a_read_that_changes_it() => OnUi(async () =>
    {
        using var wall = await Forty();
        var window = new Window { Width = 381, Height = 600, Content = new PhoneWallView { DataContext = wall } };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var before = PillButton(window, 20);

        _sessions[20] = _sessions[20] with { State = "asking", Title = "renamed" };
        await wall.Refresh(Cancel);
        Dispatcher.UIThread.RunJobs();

        Assert.Same(before, PillButton(window, 20));
        window.Close();
    });

    [Fact]
    public async Task A_renamed_session_keeps_its_pill_with_the_new_name()
    {
        using var wall = await Forty();
        var pill = wall.Pills[5];

        _sessions[5] = _sessions[5] with { Title = "renamed" };
        await wall.Refresh(Cancel);

        Assert.Same(pill, wall.Pills[5]);
        Assert.Equal("renamed", pill.Name);
    }

    [Fact]
    public async Task With_two_panes_a_page_turn_moves_the_pick_on_the_old_pills()
    {
        _sessions.AddRange([Session("a"), Session("b"), Session("c"), Session("d")]);
        using var wall = Wall();
        wall.SetWidth(866);
        wall.Show();
        await wall.Refresh(Cancel);
        var (first, last) = (wall.Pills[0], wall.Pills[3]);
        Assert.True(first.IsSelected);

        wall.Select("claude-code/d");

        Assert.Same(first, wall.Pills[0]);
        Assert.Same(last, wall.Pills[3]);
        Assert.False(first.IsSelected);
        Assert.True(last.IsSelected);
        Assert.Equal(2, wall.Pills.Count(static p => p.IsSelected));
    }

    private static Button PillButton(Window window, int at)
    {
        var pills = window.GetVisualDescendants().OfType<ItemsControl>().Single(static c => string.Equals(c.Name, "WallPills", StringComparison.Ordinal));
        return pills.ContainerFromIndex(at)!.GetVisualDescendants().OfType<Button>().Single();
    }

    private static Task OnUi(Func<Task> body) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(PhoneWallTests).Assembly).Dispatch(
        async () =>
        {
            await body();
            return true;
        },
        TestContext.Current.CancellationToken);
}
