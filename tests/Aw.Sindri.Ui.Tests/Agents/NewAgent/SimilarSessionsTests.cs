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
    [InlineData("continue on fix/GH-12", "")]
    [InlineData("#\uff11\uff12", "")]
    public void A_reference_in_the_text_finds_the_sessions_on_it(string text, string expected) =>
        Assert.Equal(expected, string.Join(',', Form(text, "sindri").Rows.Select(r => r.Ref)));

    [Fact]
    public void A_bare_number_means_the_chosen_repos_number() =>
        Assert.Equal("claude-code/s3", string.Join(',', Form("#12", "other").Rows.Select(r => r.Ref)));

    [Fact]
    public void A_session_that_is_no_longer_live_is_not_named()
    {
        var similar = new SimilarSessionsViewModel();
        similar.Take([_board], [Session("s3", launch: null)]);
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
    public void A_clone_under_another_folder_name_matches_through_its_sessions_on_the_repos_board()
    {
        var similar = new SimilarSessionsViewModel();
        similar.Take([_board], [Session("s1", launch: null, repo: "sindri-work")]);
        similar.Check("#12", "sindri-work");

        Assert.Equal("claude-code/s1", Assert.Single(similar.Rows).Ref);
    }

    [Fact]
    public void A_bare_number_names_nothing_when_two_owners_have_that_repo_name_and_no_session_tells_them_apart()
    {
        var similar = new SimilarSessionsViewModel();
        similar.Take([Repo("o", "s1"), Repo("me", "s2")], [Session("s1", launch: null, repo: "x"), Session("s2", launch: null, repo: "x")]);
        similar.Check("#12", "sindri");
        var bare = similar.Rows.Count;
        similar.Check("me/sindri#12", "sindri");

        Assert.Equal((0, "claude-code/s2"), (bare, Assert.Single(similar.Rows).Ref));
    }

    [Fact]
    public void A_card_key_with_its_own_repo_is_matched()
    {
        var board = new ComposedBoardView(_board.Board, [new BoardCardView(new BoardCardRowView("c1", "In Progress", "one", IssueKey: "o/sindri#77"), Sessions: ["s1"])], [], LeftBehind: 0);
        var similar = new SimilarSessionsViewModel();
        similar.Take([board], _live);
        similar.Check("#77", "sindri");

        Assert.Equal("claude-code/s1", Assert.Single(similar.Rows).Ref);
    }

    [Fact]
    public void A_changed_ticket_changes_the_warning_and_a_typed_key_in_small_letters_counts()
    {
        var form = NewForm();
        form.Similar.Take([_board], _live);
        form.Ticket = "gh-12";
        var first = Assert.Single(form.Similar.Rows).Ref;
        form.Ticket = "abc-7";

        Assert.Equal(("claude-code/s1", "claude-code/s2"), (first, Assert.Single(form.Similar.Rows).Ref));
    }

    [Fact]
    public void Opening_again_drops_the_old_list_and_asks_for_a_new_one()
    {
        var form = NewForm();
        form.Similar.Take([_board], _live);
        form.Prompt = "#12";
        var asked = 0;
        form.SimilarStale += (_, _) => asked++;
        form.Close();

        form.Open();

        Assert.Equal((false, 1), (form.Similar.HasRows, asked));
    }

    [Fact]
    public async Task A_background_start_asks_for_a_new_list()
    {
        var form = NewForm();
        var asked = 0;
        form.SimilarStale += (_, _) => asked++;

        await form.Start(background: true, TestContext.Current.CancellationToken);

        Assert.Equal(1, asked);
    }

    [Fact]
    public void One_press_on_a_row_closes_the_form_keeps_the_text_and_asks_for_that_session()
    {
        var form = NewForm();
        form.Similar.Take([_board], _live);
        form.Prompt = "fix #12";
        DeepLink? asked = null;
        form.SessionRequested += (_, e) => asked = e.Link;

        form.GoToSession(Assert.Single(form.Similar.Rows).Ref);

        Assert.Equal((false, "fix #12", new DeepLink(DeepLinkKind.Session, "claude-code/s1")), (form.IsOpen, form.Prompt, asked));
    }

    // the start route has no ticket field, so no board links the new session to the ticket yet
    [Theory]
    [InlineData("#12", "", "#12")]
    [InlineData("", "fix o/sindri#12", "#12")]
    [InlineData("abc-7", "", "ABC-7: again")]
    [InlineData("login bug", "fix o/sindri#12", "#12")]
    public async Task A_session_this_form_started_is_named_when_the_same_work_is_typed_again(string ticket, string prompt, string again)
    {
        var form = NewForm();
        form.Ticket = ticket;
        form.Prompt = prompt;
        await form.Start(background: true, TestContext.Current.CancellationToken);

        form.Similar.Take([], [Session("s9", launch: null, tmux: "sindri-act000001")]);
        form.Prompt = again;

        Assert.Equal("claude-code/s9", Assert.Single(form.Similar.Rows).Ref);
    }

    [Fact]
    public async Task A_session_this_form_started_is_not_named_for_other_work_or_once_it_is_gone()
    {
        var form = NewForm();
        form.Ticket = "#12";
        form.Prompt = "not like #40";
        await form.Start(background: true, TestContext.Current.CancellationToken);

        form.Similar.Take([], [Session("s9", launch: null, tmux: "sindri-act000001")]);
        form.Prompt = "#40 or me/other#12";
        var other = form.Similar.HasRows;
        form.Similar.Take([], [Session("s8", launch: null)]);
        form.Prompt = "#12";

        Assert.Equal((false, false), (other, form.Similar.HasRows));
    }

    private static NewAgentFormViewModel NewForm()
    {
        var form = new NewAgentFormViewModel(
            () => new Uri("http://127.0.0.1:7480"), new FakeNewAgentRoute(), new FakeClipboard(), [new RepoChoice("sindri", Onboarded: true)], new NewAgentDefaults(Repo: null, Agent: null), () => "act000001");
        form.Open();
        return form;
    }

    private static ComposedBoardView Repo(string owner, string session) => new(
        new BoardRowView("repo:" + owner + ":sindri", "sindri", [], Repo: owner + "/sindri"),
        [new BoardCardView(new BoardCardRowView("c" + owner, "In Progress", "one", IssueKey: "GH-12"), Sessions: [session])],
        [],
        LeftBehind: 0);

    private static SimilarSessionsViewModel Form(string text, string repo)
    {
        var similar = new SimilarSessionsViewModel();
        similar.Take([_board], _live);
        similar.Check(text, repo);
        return similar;
    }

    private static SessionRowView Session(string id, string? launch, string repo = "sindri", string tmux = "x") => new(
        "claude-code/" + id, "claude-code", "Claude Code", id, IdKnown: true, "running", Asking: null, StateSource: "hook", Estimated: false, Repo: repo, Worktree: null,
        new SessionHostView("tmux", "tmux", SocketKind: "default", AttachedClients: 0, Terminal: null, Session: tmux, Pane: "%1", Socket: "default"),
        Lane: null, LaunchId: launch, StartedAt: null, Since: default, new SessionFocusView("none", Possible: false, Why: null), Title: "title " + id, Pid: null);
}
