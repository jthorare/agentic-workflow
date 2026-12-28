using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.Api.Sessions;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Agents;

namespace Aw.Sindri.Ui.Tests.Agents.NewAgent;

/// <summary>The New agent form names the live sessions that already work on the card, issue or pull request its text names (issue 6113).</summary>
[Lane(TestLane.Unit)]
public sealed class SimilarSessionsTests
{
    private static readonly ComposedBoardView _board = new(
        new BoardRowView("repo:o:sindri", "sindri", [], Repo: "o/sindri"),
        [new BoardCardView(new BoardCardRowView("c1", "In Progress", "one", IssueKey: "GH-12"), Sessions: ["s1"]),
         new BoardCardView(new BoardCardRowView("c2", "In Progress", "two", IssueKey: "ABC-7", PrimaryPr: "o/sindri#40"), Sessions: ["snd-l2"])],
        [new BoardPrOnlyCardView(new BoardPrStatusView("o/other#12", "t", null, null, Draft: false, null, null, null, default), "In Review", Sessions: ["s3"])],
        LeftBehind: 0);

    private static readonly SessionRowView[] _live = [Session("s1", launch: null), Session("s2", "l2"), Session("s3", launch: null)];

    [Theory]
    [InlineData("fix #12", "claude-code/s1")]
    [InlineData("fix GH-12 now", "claude-code/s1")]
    [InlineData("see https://github.com/o/sindri/issues/12", "claude-code/s1")]
    [InlineData("o/sindri#40 is red", "claude-code/s2")]
    [InlineData("https://github.com/o/sindri/pull/40/files", "claude-code/s2")]
    [InlineData("ABC-7: again", "claude-code/s2")]
    [InlineData("o/other#12", "claude-code/s3")]
    [InlineData("#12 and #40", "claude-code/s1,claude-code/s2")]
    [InlineData("fix the utf-8 bug", "")]
    [InlineData("colour &#12; and a/b12", "")]
    [InlineData("#999", "")]
    public void A_reference_in_the_text_finds_the_sessions_on_it(string text, string expected) =>
        Assert.Equal(expected, string.Join(',', Form(text, "sindri").Rows.Select(r => r.Ref)));

    [Fact]
    public void A_bare_number_means_the_chosen_repos_number() =>
        Assert.Equal("claude-code/s3", string.Join(',', Form("#12", "other").Rows.Select(r => r.Ref)));

    [Fact]
    public void A_session_that_is_no_longer_live_is_not_named()
    {
        var similar = new SimilarSessionsViewModel();
        similar.Take([_board], []);
        similar.Check("#12", "sindri");

        Assert.False(similar.HasRows);
    }

    [Fact]
    public void A_row_says_what_it_is_on_who_runs_it_and_its_state()
    {
        var row = Assert.Single(Form("#12", "sindri").Rows);

        Assert.Equal(("#12 · Claude Code · Working", "title s1"), (row.Detail, row.Title));
    }

    [Fact]
    public void Three_sessions_are_listed_and_the_rest_are_counted()
    {
        var board = new ComposedBoardView(_board.Board, [new BoardCardView(new BoardCardRowView("c1", "In Progress", "one", IssueKey: "GH-12"), Sessions: ["a", "b", "c", "d"])], [], LeftBehind: 0);
        var similar = new SimilarSessionsViewModel();
        similar.Take([board], [Session("a", null), Session("b", null), Session("c", null), Session("d", null)]);
        similar.Check("#12", "sindri");

        Assert.Equal((3, "and 1 more"), (similar.Rows.Count, similar.MoreText));
    }

    [Fact]
    public void One_press_on_a_row_closes_the_form_keeps_the_text_and_asks_for_that_session()
    {
        var form = new NewAgentFormViewModel(
            () => new Uri("http://127.0.0.1:7480"), new FakeNewAgentRoute(), new FakeClipboard(), [new RepoChoice("sindri", Onboarded: true)], new NewAgentDefaults(Repo: null, Agent: null), () => "act000001");
        form.Open();
        form.Similar.Take([_board], _live);
        form.Prompt = "fix #12";
        DeepLink? asked = null;
        form.SessionRequested += (_, e) => asked = e.Link;

        form.GoToSession(Assert.Single(form.Similar.Rows).Ref);

        Assert.Equal((false, "fix #12", new DeepLink(DeepLinkKind.Session, "claude-code/s1")), (form.IsOpen, form.Prompt, asked));
    }

    private static SimilarSessionsViewModel Form(string text, string repo)
    {
        var similar = new SimilarSessionsViewModel();
        similar.Take([_board], _live);
        similar.Check(text, repo);
        return similar;
    }

    private static SessionRowView Session(string id, string? launch) => new(
        "claude-code/" + id, "claude-code", "Claude Code", id, IdKnown: true, "running", Asking: null, StateSource: "hook", Estimated: false, Repo: "sindri", Worktree: null,
        new SessionHostView("tmux", "tmux", SocketKind: "default", AttachedClients: 0, Terminal: null, Session: "x", Pane: "%1", Socket: "default"),
        Lane: null, LaunchId: launch, StartedAt: null, Since: default, new SessionFocusView("none", Possible: false, Why: null), Title: "title " + id, Pid: null);
}
