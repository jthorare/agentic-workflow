using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Aw.Kernel;
using Aw.RemoteLink.Core;
using Aw.Sindri.Ui.Api.Sessions;
using Aw.Sindri.Ui.Phone.LiveWall;
using Aw.Sindri.Ui.Phone.Terminal;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Phone.Views;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.Tests.LiveWall;

/// <summary>A fold made on another tab: the Wall dials only what the new width shows.</summary>
[Trait("Lane", "integration")]
public sealed class PhoneWallTabFoldTests
{
    [Fact]
    public Task Coming_to_the_wall_after_closing_the_phone_on_another_tab_dials_one_terminal() => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(PhoneWallTabFoldTests).Assembly).Dispatch(
        async () =>
        {
            var dialled = 0;
            using var wall = Wall(() => dialled++);
            var (window, home) = Show(wall);
            home.Tab = "Wall";
            await wall.Refresh(TestContext.Current.CancellationToken);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(2, wall.Panes.Count);
            home.Tab = "First";
            Dispatcher.UIThread.RunJobs();
            (window.Width, window.Height) = (381, 678);
            Dispatcher.UIThread.RunJobs();
            var before = dialled;

            home.Tab = "Wall";
            Dispatcher.UIThread.RunJobs();

            Assert.Equal((1, 1), (dialled - before, wall.Panes.Count));
            window.Close();
            return true;
        },
        TestContext.Current.CancellationToken);

    private static PhoneWallViewModel Wall(Action dials)
    {
        SessionRowView[] sessions = [Session("a"), Session("b")];
        return new PhoneWallViewModel(
            _ => Task.FromResult<Result<SessionList>>(new SessionList(sessions, [], [], new SessionListCounts(2, 0, 0), Empty: null, DateTimeOffset.UnixEpoch)),
            _ =>
            {
                dials();
                return new SilentTerminal();
            });
    }

    // the open phone, on a connected computer with the wall as its second tab
    private static (Window Window, HomeViewModel Home) Show(PhoneWallViewModel wall)
    {
        var home = new HomeViewModel(
            new Computer(ComputerId.Create("studio").Value, "studio-mac", "studio-mac.local", "dev"),
            static () => Task.CompletedTask,
            static () => { },
            _ => [new PhonePage("First", new Blank(), static () => new Panel()), new PhonePage("Wall", wall, static () => new PhoneWallView())]);
        home.Follow(LinkState.Connected(7415));
        var view = new PhoneView();
        view.Slot.Content = home;
        var window = new Window { Width = 866, Height = 669, Content = view };
        window.Show();
        return (window, home);
    }

    private static SessionRowView Session(string id) => new(
        "claude-code/" + id, "claude-code", "Claude", id, IdKnown: true, "running", Asking: null, "hook", Estimated: false, Repo: null, Worktree: null,
        new SessionHostView("tmux", "tmux", "tmux", 0, Terminal: null, Session: null, Pane: null, Socket: null), Lane: null, LaunchId: null, StartedAt: null, DateTimeOffset.UnixEpoch,
        new SessionFocusView("none", Possible: false, Why: null), Title: "session " + id, Pid: null);

    private sealed class SilentTerminal : IWallTerminal
    {
        public Control View { get; } = new Border();

        public void Dispose()
        {
        }
    }

    private sealed class Blank : ObservableObject, IPhoneTab
    {
        public PhoneCommand Reload { get; } = new(static () => Task.CompletedTask);

        public void Shown(bool on)
        {
        }
    }
}
