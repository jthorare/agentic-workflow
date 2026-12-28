using System.Globalization;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel;
using Aw.Sindri.Ui.Api.Sessions;
using Aw.Sindri.Ui.Phone.LiveWall;
using Aw.Sindri.Ui.Phone.Sindri;
using Aw.Sindri.Ui.Phone.Terminal;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.Views;

namespace Aw.Sindri.Ui.Phone.Tests.LiveWall;

/// <summary>A pill as it is drawn: one button for as long as its session lives.</summary>
[Trait("Lane", "integration")]
public sealed class PhoneWallPillButtonTests
{
    [Fact]
    public Task The_button_of_pill_20_stays_over_a_read_that_changes_it() => OnUi(async () =>
    {
        List<SessionRowView> sessions = [.. Enumerable.Range(0, 40).Select(static i => Session(i.ToString(CultureInfo.InvariantCulture)))];
        var terminals = new FakeTerminals();
        terminals.Add();
        using var wall = new PhoneWallViewModel(
            _ => Task.FromResult<Result<SessionList>>(new SessionList([.. sessions], [], [], new SessionListCounts(sessions.Count, 0, 0), Empty: null, DateTimeOffset.UnixEpoch)),
            target => new PhoneTerminal(terminals, static () => RemoteSindri.Address(5000), target));
        wall.Show();
        await wall.Refresh(TestContext.Current.CancellationToken);
        var window = new Window { Width = 381, Height = 600, Content = new PhoneWallView { DataContext = wall } };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var before = PillButton(window, 20);

        sessions[20] = sessions[20] with { State = "asking", Title = "renamed" };
        await wall.Refresh(TestContext.Current.CancellationToken);
        Dispatcher.UIThread.RunJobs();

        Assert.Same(before, PillButton(window, 20));
        window.Close();
    });

    private static SessionRowView Session(string id) => new(
        "claude-code/" + id, "claude-code", "Claude", id, IdKnown: true, "running", Asking: null, "hook", Estimated: false, Repo: null, Worktree: null,
        new SessionHostView("tmux", "tmux", "tmux", 0, Terminal: null, Session: null, Pane: null, Socket: null), Lane: null, LaunchId: null, StartedAt: null, DateTimeOffset.UnixEpoch, new SessionFocusView("none", Possible: false, Why: null),
        Title: "t-" + id, Pid: null);

    private static Button PillButton(Window window, int at)
    {
        var pills = window.GetVisualDescendants().OfType<ItemsControl>().Single(static c => string.Equals(c.Name, "WallPills", StringComparison.Ordinal));
        return pills.ContainerFromIndex(at)!.GetVisualDescendants().OfType<Button>().Single();
    }

    private static Task OnUi(Func<Task> body) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(PhoneWallPillButtonTests).Assembly).Dispatch(
        async () =>
        {
            await body();
            return true;
        },
        TestContext.Current.CancellationToken);
}
