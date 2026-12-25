using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Sessions;

namespace Aw.Sindri.Tests.Boards;

/// <summary>
/// Which sessions a board holds (issue 5537): a repo's default board holds the repo's sessions, a Linear-project or custom board only the sessions linked to one of its open cards,
/// by card, PR or issue key. A repo match alone never puts a session on a project or custom board.
/// </summary>
public sealed class BoardSessionScopeTests
{
    private static readonly DateTimeOffset _at = new(2026, 12, 18, 9, 0, 0, TimeSpan.Zero);
    private static readonly BoardRow _default = new(BoardId.From("repo:jthorare:web"), "web", [], "jthorare/web", _at);
    private static readonly BoardRow _project = new(BoardId.From("brd_proj"), "Checkout", [], "jthorare/web", _at, ProjectKey: "linear:project/abc");
    private static readonly BoardRow _custom = new(BoardId.From("brd_custom"), "Sprint", [], "jthorare/web", _at);
    private static readonly BoardRow _customNoRepo = new(BoardId.From("brd_all"), "Everything", [], Repo: null, _at);
    private static readonly BoardRow _defaultNoRepo = new(BoardId.From("repo:every"), "every", [], Repo: null, _at);

    [Theory, Trait("Lane", "unit")]
    [InlineData("repo:jthorare:web", null, true)]
    [InlineData("repo:jthorare:web", "linear:project/abc", false)]
    [InlineData("brd_x", null, false)]
    public void Only_a_repo_board_without_a_project_is_a_default_repo_board(string id, string? project, bool expected) =>
        Assert.Equal(expected, BoardSessionScope.IsDefaultRepoBoard(new BoardRow(BoardId.From(id), "n", [], "a/b", _at, ProjectKey: project)));

    [Fact, Trait("Lane", "unit")]
    public void A_default_board_holds_every_session_in_its_repo_and_none_elsewhere()
    {
        IReadOnlySet<string> linked = new HashSet<string>(StringComparer.Ordinal);

        Assert.True(BoardSessionScope.Matches(Session("a", "web"), _default, linked));
        Assert.False(BoardSessionScope.Matches(Session("b", "other"), _default, linked));
        Assert.False(BoardSessionScope.Matches(Session("c", repo: null), _default, linked));
    }

    [Fact, Trait("Lane", "unit")]
    public void A_default_board_with_no_repo_holds_every_session() =>
        Assert.True(BoardSessionScope.Matches(Session("a", "anything"), _defaultNoRepo, new HashSet<string>(StringComparer.Ordinal)));

    [Theory, Trait("Lane", "unit")]
    [InlineData("project")]
    [InlineData("custom")]
    [InlineData("customNoRepo")]
    public void A_project_or_custom_board_holds_no_session_for_its_repo_alone(string kind)
    {
        var board = kind switch { "project" => _project, "custom" => _custom, _ => _customNoRepo };

        Assert.False(BoardSessionScope.Matches(Session("a", "web"), board, new HashSet<string>(StringComparer.Ordinal)));
    }

    [Fact, Trait("Lane", "unit")]
    public void A_project_board_holds_a_session_linked_to_one_of_its_open_cards()
    {
        var cards = new[] { Card("c1", _project.Id, issue: null, pr: null), Card("c2", _custom.Id, issue: null, pr: null) };
        var links = new[] { Link("linked", BoardCardId.From("c1")), Link("other-board", BoardCardId.From("c2")), Link("nowhere", card: null) };

        var linked = BoardSessionScope.LinkedSessions(_project, cards, links);

        Assert.True(BoardSessionScope.Matches(Session("linked", "web"), _project, linked));
        Assert.False(BoardSessionScope.Matches(Session("other-board", "web"), _project, linked));
        Assert.False(BoardSessionScope.Matches(Session("nowhere", "web"), _project, linked));
    }

    [Fact, Trait("Lane", "unit")]
    public void A_session_linked_to_an_archived_card_is_not_on_the_board()
    {
        var cards = new[] { Card("c1", _project.Id, issue: null, pr: null) with { Archived = true } };

        var linked = BoardSessionScope.LinkedSessions(_project, cards, [Link("a", BoardCardId.From("c1"))]);

        Assert.Empty(linked);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_session_linked_by_a_card_PR_or_issue_key_is_on_the_board()
    {
        var cards = new[] { Card("c1", _custom.Id, issue: "ENG-7", pr: "jthorare/web#12") };
        var links = new[] { Link("by-pr", card: null, pr: "jthorare/web#12"), Link("by-issue", card: null, issue: "eng-7"), Link("unrelated", card: null, pr: "jthorare/web#99", issue: "ENG-8") };

        var linked = BoardSessionScope.LinkedSessions(_custom, cards, links);

        Assert.Equal(["by-issue", "by-pr"], linked.Order(StringComparer.Ordinal), StringComparer.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_default_board_holds_the_sessions_of_every_clone_and_a_record_lands_in_one_gh6468()
    {
        var origin = new PullRepo("github.com", "jthorare", "web");
        var paths = new Dictionary<string, string>(StringComparer.Ordinal) { ["web-third"] = "/work/web-third", ["web-second"] = "/work/web-second" };
        var clones = GitHubPlaces.ClonesOf("jthorare/web", paths, new ClonedFrom(origin));
        IReadOnlySet<string> linked = new HashSet<string>(StringComparer.Ordinal);

        Assert.True(BoardSessionScope.Matches(Session("a", "web-second"), _default, linked, clones));
        Assert.True(BoardSessionScope.Matches(Session("b", "web-third"), _default, linked, clones));
        Assert.False(BoardSessionScope.Matches(Session("c", "other"), _default, linked, clones));
        Assert.Equal("web-second", GitHubPlaces.Match(["jthorare/web"], paths.ToDictionary(static p => p.Key, _ => (PullRepo?)origin, StringComparer.Ordinal))["jthorare/web"]);
    }

    private sealed class ClonedFrom(PullRepo origin) : IRepoOrigins
    {
        public PullRepo? Of(string path) => origin;
    }

    private static BoardCardRow Card(string id, BoardId board, string? issue, string? pr) =>
        new(BoardCardId.From(id), board, "To Do", "t", issue, pr, HandsOff: false, 1, _at);

    private static SessionLinkRow Link(string session, BoardCardId? card, string? pr = null, string? issue = null) =>
        new(SessionId.From(session), ProjectId: null, issue, pr, card, _at);

    private static ObservedSession Session(string id, string? repo) =>
        new(new SessionRef(AgentId.From("claude-code"), SessionId.From(id)), Pid: 1, StartTicks: 1, SessionState.Running, StateSource.Hook, _at)
        {
            IdKnown = true,
            Repo = repo is null ? null : RepoName.From(repo),
        };
}
