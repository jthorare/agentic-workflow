using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.Api.Sessions;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Agents;
using Aw.Sindri.Ui.Views.Agents;

namespace Aw.Sindri.Ui.Frames.Tests.Views;

/// <summary>The warning about running sessions while the form stays open (issue 6113): what moves, what keeps focus and what is said.</summary>
public sealed partial class NewAgentFormFrameTests
{
    [Fact]
    public async Task A_warning_that_comes_and_goes_moves_neither_Start_nor_Show_it_6113()
    {
        var stayed = await OnForm(async (form, view, window) =>
        {
            await form.Start(background: true, Token);
            form.Ticket = "#12";
            (Point?, Point?) Places()
            {
                Settle(window);
                return (view.FindControl<Button>("NewAgentStart")!.TranslatePoint(default, window), view.FindControl<Button>("NewAgentShowIt")!.TranslatePoint(default, window));
            }

            var before = Places();
            Take(form, "s1");
            var shown = Places();
            Take(form);
            return before == shown && before == Places();
        });

        Assert.True(stayed);
    }

    [Fact]
    public async Task A_named_session_is_said_once_the_ticket_box_is_left_6113()
    {
        var said = await OnForm((form, view, window) =>
        {
            view.FindControl<TextBox>("NewAgentTicket")!.Focus();
            form.Ticket = "#12";
            Take(form, "s1");
            view.FindControl<ComboBox>("NewAgentRepo")!.Focus();
            Settle(window);
            return Task.FromResult(view.FindControl<TextBlock>("NewAgentSimilarAnnouncement")!.Text);
        });

        Assert.Contains("title s1", said, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_focused_row_keeps_focus_when_another_comes_and_goes_6113()
    {
        var kept = await OnForm((form, view, window) =>
        {
            form.Ticket = "#12";
            Take(form, "s2");
            Settle(window);
            var button = RowButton(view, "s2");
            button.Focus();
            Take(form, "s1", "s2");
            Settle(window);
            var withMore = button.IsFocused;
            Take(form, "s2");
            Settle(window);
            return Task.FromResult((withMore, button.IsFocused));
        });

        Assert.Equal((true, true), kept);
    }

    [Fact]
    public async Task Focus_on_a_row_whose_session_ends_goes_to_the_ticket_box_6113()
    {
        var focused = await OnForm((form, view, window) =>
        {
            form.Ticket = "#12";
            Take(form, "s1", "s2");
            Settle(window);
            RowButton(view, "s1").Focus(NavigationMethod.Tab);
            Take(form, "s2");
            Settle(window);
            return Task.FromResult(view.FindControl<TextBox>("NewAgentTicket")!.IsFocused);
        });

        Assert.True(focused);
    }

    private static Button RowButton(NewAgentFormView view, string id) =>
        view.GetVisualDescendants().OfType<Button>().Single(b => b.DataContext is SimilarSessionRow row && row.Ref.EndsWith("/" + id, StringComparison.Ordinal));

    private static void Settle(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
    }

    // the board links the sessions s1 and s2 to GH-12; these of them are live
    private static void Take(NewAgentFormViewModel form, params string[] live) => form.Similar.Take(
        [new ComposedBoardView(new BoardRowView("repo:o:sindri", "sindri", [], Repo: "o/sindri"), [new BoardCardView(new BoardCardRowView("c1", "In Progress", "one", IssueKey: "GH-12"), Sessions: ["s1", "s2"])], [], LeftBehind: 0)],
        [.. live.Select(Live)]);

    private static SessionRowView Live(string id) => new(
        "claude-code/" + id, "claude-code", "Claude Code", id, IdKnown: true, "running", Asking: null, StateSource: "hook", Estimated: false, Repo: "sindri", Worktree: null,
        new SessionHostView("tmux", "tmux", SocketKind: "default", AttachedClients: 0, Terminal: null, Session: "x", Pane: "%1", Socket: "default"),
        Lane: null, LaunchId: null, StartedAt: null, Since: default, new SessionFocusView("none", Possible: false, Why: null), Title: "title " + id, Pid: null);

    private static Task<T> OnForm<T>(Func<NewAgentFormViewModel, NewAgentFormView, Window, Task<T>> act) =>
        HeadlessUnitTestSession.GetOrStartForAssembly(typeof(NewAgentFormFrameTests).Assembly).Dispatch(async () =>
        {
            var form = new NewAgentFormViewModel(
                () => new Uri("http://127.0.0.1:7480"), new FakeNewAgentRoute(), new FakeClipboard(), [new RepoChoice("sindri", Onboarded: true)], new NewAgentDefaults(Repo: null, Agent: null), () => "act000001");
            var view = new NewAgentFormView { DataContext = form };
            var window = new Window { Width = 440, Height = 900, Content = view };
            window.Show();
            form.Open();
            Settle(window);
            try
            {
                return await act(form, view, window);
            }
            finally
            {
                window.Close();
            }
        }, Token);
}
