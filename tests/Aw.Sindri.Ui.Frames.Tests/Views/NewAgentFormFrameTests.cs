using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.Api.Sessions;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Agents;
using Aw.Sindri.Ui.Views.Agents;

namespace Aw.Sindri.Ui.Frames.Tests.Views;

/// <summary>The New agent form hosted alone at 1000 wide (DG2 frame f1-form-default-1000): it shows, the counter reads "0 / 8,000" and the three agents (Claude Code, Codex, Antigravity) are listed.</summary>
[Lane(TestLane.Integration)]
public sealed class NewAgentFormFrameTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_form_at_1000_wide_shows_the_empty_counter_and_lists_three_agents()
    {
        var result = await HeadlessUnitTestSession.GetOrStartForAssembly(typeof(NewAgentFormFrameTests).Assembly).Dispatch(() =>
        {
            var form = new NewAgentFormViewModel(
                () => new Uri("http://127.0.0.1:7480"),
                new FakeNewAgentRoute(),
                new FakeClipboard(),
                [new RepoChoice("sindri", Onboarded: true)],
                new NewAgentDefaults(Repo: null, Agent: null),
                () => "act000001");
            form.Open();
            var view = new NewAgentFormView { DataContext = form };
            var window = new Window { Width = 1000, Height = 900, Content = view };
            window.Show();
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            try
            {
                var agents = view.FindControl<ComboBox>("NewAgentAgent")!;
                return (view.IsEffectivelyVisible, form.PromptCount, agents.ItemCount, view.FindControl<Button>("NewAgentStart")!.IsEnabled);
            }
            finally
            {
                window.Close();
            }
        }, Token);

        Assert.Equal((true, "0 / 8,000", 3, true), result);
    }

    [Fact]
    public async Task A_repo_picked_in_the_open_form_survives_a_new_repo_list_3888()
    {
        var result = await HeadlessUnitTestSession.GetOrStartForAssembly(typeof(NewAgentFormFrameTests).Assembly).Dispatch(() =>
        {
            var form = new NewAgentFormViewModel(
                () => new Uri("http://127.0.0.1:7480"),
                new FakeNewAgentRoute(),
                new FakeClipboard(),
                [new RepoChoice("sindri", Onboarded: true), new RepoChoice("ledgerly", Onboarded: true)],
                new NewAgentDefaults(Repo: null, Agent: null),
                () => "act000001");
            form.Open();
            var view = new NewAgentFormView { DataContext = form };
            var window = new Window { Width = 1000, Height = 900, Content = view };
            window.Show();
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            try
            {
                form.Repo = form.Repos[1];
                Dispatcher.UIThread.RunJobs();

                form.SetRepos([new RepoChoice("sindri", Onboarded: true), new RepoChoice("ledgerly", Onboarded: true)], new NewAgentDefaults("sindri", Agent: null));
                Dispatcher.UIThread.RunJobs();

                return form.Repo?.Name;
            }
            finally
            {
                window.Close();
            }
        }, Token);

        Assert.Equal("ledgerly", result);
    }

    [Fact]
    public async Task A_ticket_with_a_running_session_shows_the_warning_above_Start_6113()
    {
        var result = await HeadlessUnitTestSession.GetOrStartForAssembly(typeof(NewAgentFormFrameTests).Assembly).Dispatch(() =>
        {
            var form = new NewAgentFormViewModel(
                () => new Uri("http://127.0.0.1:7480"),
                new FakeNewAgentRoute(),
                new FakeClipboard(),
                [new RepoChoice("sindri", Onboarded: true)],
                new NewAgentDefaults(Repo: null, Agent: null),
                () => "act000001");
            form.Open();
            var view = new NewAgentFormView { DataContext = form };
            var window = new Window { Width = 440, Height = 900, Content = view };
            window.Show();
            Dispatcher.UIThread.RunJobs();
            try
            {
                var warning = view.FindControl<StackPanel>("NewAgentSimilar")!;
                var before = warning.IsVisible;
                form.Similar.Take(
                    [new ComposedBoardView(new BoardRowView("repo:o:sindri", "sindri", [], Repo: "o/sindri"), [new BoardCardView(new BoardCardRowView("c1", "In Progress", "one", IssueKey: "GH-12"), Sessions: ["s1"])], [], LeftBehind: 0)],
                    [new SessionRowView("claude-code/s1", "claude-code", "Claude Code", "s1", IdKnown: true, "running", Asking: null, StateSource: "hook", Estimated: false, Repo: "sindri", Worktree: null,
                        new SessionHostView("tmux", "tmux", SocketKind: "default", AttachedClients: 0, Terminal: null, Session: "x", Pane: "%1", Socket: "default"),
                        Lane: null, LaunchId: null, StartedAt: null, Since: default, new SessionFocusView("none", Possible: false, Why: null), Title: "one", Pid: null)]);
                form.Ticket = "#12";
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                return (before, warning.IsVisible);
            }
            finally
            {
                window.Close();
            }
        }, Token);

        Assert.Equal((false, true), result);
    }

    [Fact]
    public async Task A_warning_that_comes_and_goes_is_said_and_moves_neither_Start_nor_the_ticket_box_6113()
    {
        var result = await HeadlessUnitTestSession.GetOrStartForAssembly(typeof(NewAgentFormFrameTests).Assembly).Dispatch(() =>
        {
            var form = new NewAgentFormViewModel(
                () => new Uri("http://127.0.0.1:7480"),
                new FakeNewAgentRoute(),
                new FakeClipboard(),
                [new RepoChoice("sindri", Onboarded: true)],
                new NewAgentDefaults(Repo: null, Agent: null),
                () => "act000001");
            form.Open();
            var view = new NewAgentFormView { DataContext = form };
            var window = new Window { Width = 440, Height = 900, Content = view };
            window.Show();
            Dispatcher.UIThread.RunJobs();
            try
            {
                form.Ticket = "#12";
                (Point? Start, Point? Ticket) Places()
                {
                    Dispatcher.UIThread.RunJobs();
                    window.UpdateLayout();
                    return (view.FindControl<Button>("NewAgentStart")!.TranslatePoint(default, window), view.FindControl<TextBox>("NewAgentTicket")!.TranslatePoint(default, window));
                }

                var before = Places();
                form.Similar.Take(
                    [new ComposedBoardView(new BoardRowView("repo:o:sindri", "sindri", [], Repo: "o/sindri"), [new BoardCardView(new BoardCardRowView("c1", "In Progress", "one", IssueKey: "GH-12"), Sessions: ["s1"])], [], LeftBehind: 0)],
                    [new SessionRowView("claude-code/s1", "claude-code", "Claude Code", "s1", IdKnown: true, "running", Asking: null, StateSource: "hook", Estimated: false, Repo: "sindri", Worktree: null,
                        new SessionHostView("tmux", "tmux", SocketKind: "default", AttachedClients: 0, Terminal: null, Session: "x", Pane: "%1", Socket: "default"),
                        Lane: null, LaunchId: null, StartedAt: null, Since: default, new SessionFocusView("none", Possible: false, Why: null), Title: "one", Pid: null)]);
                var shown = Places();
                var said = view.FindControl<TextBlock>("NewAgentSimilarAnnouncement")!.Text;
                form.Similar.Take([], []);
                var gone = Places();
                return (Stayed: before == shown && before == gone, Said: said?.Contains("one", StringComparison.Ordinal) == true);
            }
            finally
            {
                window.Close();
            }
        }, Token);

        Assert.Equal((true, true), result);
    }
}
