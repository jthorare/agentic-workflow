using System.Net;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Agents;
using Aw.Sindri.Ui.ViewModels.Shell;

namespace Aw.Sindri.Ui.Tests.Agents.NewAgent;

/// <summary>The warning about running sessions when its reads are late, fail or are out of date (issue 6113). Where the order of the answers matters, the test holds a board read.</summary>
public sealed partial class NewAgentShellTests
{
    private const string SindriRead = "get repo:o:sindri";

    [Fact]
    public Task An_older_read_that_lands_after_a_newer_one_shows_none_of_its_sessions_6113() => UiThread.Run(async () =>
    {
        var shell = await OnAgents();
        var (first, second) = TwoRunning(shell);
        _server.SeedBoards(Linked("sindri", "ABC-7", first.Id));
        var held = Hold();
        shell.NewAgent.Prompt = "take ABC-7";
        await shell.OpenNewAgent(Token);
        var older = shell.SimilarRead;

        _server.SeedBoards(Linked("sindri", "ABC-7", second.Id));
        shell.NewAgent.Close();
        await shell.OpenNewAgent(Token);
        await shell.SimilarRead;
        Assert.False(older.IsCompleted);
        held.SetResult();
        await older;

        Assert.Equal(second.Ref, Assert.Single(shell.NewAgent.Similar.Rows).Ref);
    }, Token);

    [Fact]
    public Task A_read_that_lands_after_the_form_closed_does_not_show_at_the_next_open_6113() => UiThread.Run(async () =>
    {
        var shell = await OnAgents();
        var (first, _) = TwoRunning(shell);
        _server.SeedBoards(Linked("sindri", "ABC-7", first.Id));
        var held = Hold();
        shell.NewAgent.Prompt = "take ABC-7";
        await shell.OpenNewAgent(Token);
        var late = shell.SimilarRead;
        DeepLink? asked = null;
        shell.NewAgent.SessionRequested += (_, e) => asked = e.Link;

        shell.NewAgent.Close();
        Assert.False(late.IsCompleted);
        held.SetResult();
        await late;
        Assert.Equal((false, (DeepLink?)null, false), (shell.NewAgent.IsOpen, asked, shell.NewAgent.Similar.HasRows));   // a closed form takes nothing
        var next = Hold();
        await shell.OpenNewAgent(Token);

        Assert.False(shell.SimilarRead.IsCompleted);
        Assert.False(shell.NewAgent.Similar.HasRows);
        next.SetResult();
        await shell.SimilarRead;
    }, Token);

    [Fact]
    public Task A_failed_read_after_a_good_one_leaves_no_old_session_to_press_6113() => UiThread.Run(async () =>
    {
        var shell = await OnAgents();
        var (first, _) = TwoRunning(shell);
        _server.SeedBoards(Linked("sindri", "ABC-7", first.Id));
        shell.NewAgent.Prompt = "take ABC-7";
        await shell.OpenNewAgent(Token);
        await shell.SimilarRead;
        Assert.True(shell.NewAgent.Similar.HasRows);

        _server.SessionAnswer = RouteAnswer.Problem(HttpStatusCode.InternalServerError, "SND-AGENT-001", "the session read failed");
        shell.NewAgent.Close();
        await shell.OpenNewAgent(Token);
        await shell.SimilarRead;

        Assert.False(shell.NewAgent.Similar.HasRows);
    }, Token);

    [Fact]
    public Task A_good_read_that_lands_after_a_newer_failed_one_shows_nothing_6113() => UiThread.Run(async () =>
    {
        var shell = await OnAgents();
        var (first, _) = TwoRunning(shell);
        _server.SeedBoards(Linked("sindri", "ABC-7", first.Id));
        var held = Hold();
        shell.NewAgent.Prompt = "take ABC-7";
        await shell.OpenNewAgent(Token);
        var older = shell.SimilarRead;

        _server.SessionAnswer = RouteAnswer.Problem(HttpStatusCode.InternalServerError, "SND-AGENT-001", "the session read failed");
        shell.NewAgent.Close();
        await shell.OpenNewAgent(Token);
        await shell.SimilarRead;
        Assert.False(older.IsCompleted);
        held.SetResult();
        await older;

        Assert.False(shell.NewAgent.Similar.HasRows);
    }, Token);

    [Fact]
    public Task A_session_that_ended_after_the_read_opens_as_itself_and_says_it_ended_6113() => UiThread.Run(async () =>
    {
        var shell = await OnAgents();
        var (_, second) = TwoRunning(shell);
        _server.SeedBoards(Linked("sindri", "ABC-7", second.Id));
        shell.NewAgent.Prompt = "take ABC-7";
        await shell.OpenNewAgent(Token);
        await shell.SimilarRead;
        var row = Assert.Single(shell.NewAgent.Similar.Rows);

        _server.SessionOneBody = (_, _) => RouteAnswer.Problem(HttpStatusCode.NotFound, "SND-AGENT-001", "the session ended");
        shell.NewAgent.GoToSession(row.Ref);
        await ShellWait.Until(shell, () => shell.AgentSheet.IsEnded, Token);

        Assert.Equal((new DeepLink(DeepLinkKind.Session, second.Ref), second.Ref), (shell.SheetLink, shell.AgentSheet.Ref));
    }, Token);

    [Fact]
    public Task A_repo_changed_during_the_read_names_the_new_repos_session_6113() => UiThread.Run(async () =>
    {
        var shell = await OnAgents();
        var (first, second) = TwoRunning(shell);
        _server.SeedBoards(Linked("sindri", "GH-12", first.Id), Linked("other", "GH-12", second.Id));
        var held = Hold();
        shell.NewAgent.Prompt = "fix #12";
        await shell.OpenNewAgent(Token);
        shell.NewAgent.SetRepos([new RepoChoice("sindri", Onboarded: true), new RepoChoice("other", Onboarded: true)], new NewAgentDefaults("sindri", Agent: null));

        shell.NewAgent.Repo = shell.NewAgent.Repos[1];
        Assert.False(shell.SimilarRead.IsCompleted);
        held.SetResult();
        await shell.SimilarRead;

        Assert.Equal(second.Ref, Assert.Single(shell.NewAgent.Similar.Rows).Ref);
    }, Token);

    [Fact]
    public Task A_ticket_changed_during_the_read_names_only_the_new_tickets_session_6113() => UiThread.Run(async () =>
    {
        var shell = await OnAgents();
        var (first, second) = TwoRunning(shell);
        _server.SeedBoards(new ComposedBoardView(
            new BoardRowView("repo:o:sindri", "sindri", [], Repo: "o/sindri"),
            [Card("c1", "ABC-7", first.Id), Card("c2", "ABC-8", second.Id)],
            [],
            LeftBehind: 0));
        var held = Hold();
        shell.NewAgent.Ticket = "ABC-7";
        await shell.OpenNewAgent(Token);

        shell.NewAgent.Ticket = "ABC-8";
        Assert.False(shell.SimilarRead.IsCompleted);
        held.SetResult();
        await shell.SimilarRead;

        Assert.Equal(second.Ref, Assert.Single(shell.NewAgent.Similar.Rows).Ref);
    }, Token);

    // the next read of the sindri board keeps the answer it has now and waits for this
    private TaskCompletionSource Hold()
    {
        var held = new TaskCompletionSource();
        _server.HoldBoardCall(SindriRead, held.Task);
        return held;
    }

    private static ((string Id, string Ref) First, (string Id, string Ref) Second) TwoRunning(ShellViewModel shell)
    {
        var rows = shell.Agents.Groups.SelectMany(g => g.Rows).Select(r => (r.Row.Id, r.Ref)).Take(2).ToList();
        return (rows[0], rows[1]);
    }

    private static BoardCardView Card(string card, string issue, string session) =>
        new(new BoardCardRowView(card, "In Progress", "one", IssueKey: issue), Sessions: [session]);

    private static ComposedBoardView Linked(string repo, string issue, string session) =>
        new(new BoardRowView("repo:o:" + repo, repo, [], Repo: "o/" + repo), [Card("c1", issue, session)], [], LeftBehind: 0);
}
