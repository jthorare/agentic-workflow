using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Agents.Page;
using Aw.Sindri.Ui.ViewModels.Shell;

namespace Aw.Sindri.Ui.Tests.Agents.NewAgent;

/// <summary>The warning about running sessions under a lasting problem row, a renamed session and busy background reads (issue 6113).</summary>
public sealed partial class NewAgentShellTests
{
    [Theory]
    [InlineData("launcher.json", "SND-LAUNCH-011")]
    [InlineData("collector", "SND-SESSION-003")]
    public Task A_problem_row_that_is_no_failed_source_keeps_no_ended_session_6113(string source, string code) => UiThread.Run(async () =>
    {
        var shell = await OnAgents();
        var (_, second) = TwoRunning(shell);
        Serve();
        await OpenOn(shell, second.Id);

        _server.SessionAnswer = new RouteAnswer(System.Net.HttpStatusCode.OK, AgentsPageFixture.Edited(list =>
        {
            AgentsPageFixture.Remove(list, second.Ref);
            list["problems"] = new System.Text.Json.Nodes.JsonArray(new System.Text.Json.Nodes.JsonObject { ["source"] = source, ["code"] = code, ["text"] = "a lasting row" });
        }).ToJsonString());
        await Round(shell);

        Assert.False(shell.NewAgent.Similar.HasRows);
    }, Token);

    [Fact]
    public Task A_session_that_takes_its_own_id_while_a_source_fails_shows_once_6113() => UiThread.Run(async () =>
    {
        const string act = "a1";
        const string own = "cccccccc-0000-4000-8000-000000000009";
        var shell = await OnAgents();
        _server.SessionAnswer = new RouteAnswer(System.Net.HttpStatusCode.OK, AgentsPageFixture.Edited(list => Retarget(list, "claude-code/sindri-" + act, "sindri-" + act, act)).ToJsonString());
        _server.SeedBoards(new ComposedBoardView(
            new BoardRowView("repo:o:sindri", "sindri", [], Repo: "o/sindri"),
            [Card("c1", "ABC-7", "sindri-" + act), Card("c2", "ABC-7", own)],
            [],
            LeftBehind: 0));
        shell.NewAgent.Prompt = "take ABC-7 ";
        await shell.OpenNewAgent(Token);
        await shell.SimilarRead;
        Assert.Single(shell.NewAgent.Similar.Rows);
        var said = 0;
        shell.NewAgent.Similar.Voice.PropertyChanged += (_, _) => said++;

        var problems = AgentsPageFixture.Golden("sessions", "problems-source-failed")["problems"]!.DeepClone();
        _server.SessionAnswer = new RouteAnswer(System.Net.HttpStatusCode.OK, AgentsPageFixture.Edited(list =>
        {
            Retarget(list, "claude-code/" + own, own, act);
            list["problems"] = problems;
        }).ToJsonString());
        await Round(shell);

        Assert.Equal("claude-code/" + own, Assert.Single(shell.NewAgent.Similar.Rows).Ref);
        Assert.Equal(0, said);
    }, Token);

    [Fact]
    public Task The_opening_read_does_not_wait_behind_slow_background_reads_6113() => UiThread.Run(async () =>
    {
        var shell = await OnAgents();
        var (_, second) = TwoRunning(shell);
        var slow = TakeBothTurns(shell);

        _server.SeedBoards(Linked("sindri", "ABC-7", second.Id));
        shell.NewAgent.Prompt = "take ABC-7";
        await shell.OpenNewAgent(Token);
        var shown = shell.NewAgent.Similar.HasRows;
        slow.SetResult(true);

        Assert.True(shown);
    }, Token);

    [Fact]
    public Task A_re_read_that_waits_for_its_turn_does_not_throw_away_the_opening_read_6113() => UiThread.Run(async () =>
    {
        var shell = await OnAgents();
        var (_, second) = TwoRunning(shell);
        var slow = TakeBothTurns(shell);
        _server.SeedBoards(Linked("sindri", "ABC-7", second.Id));
        var held = Hold();
        shell.NewAgent.Prompt = "take ABC-7";
        await shell.OpenNewAgent(Token);
        var opening = shell.SimilarRead;

        var lists = _server.SessionsCalls;
        _server.Push(A.Event(++_sequence, "session.ended"));
        await Advance(HealthViewModel.RefreshEvery, () => shell.SimilarRead != opening && _server.SessionsCalls > lists);
        Assert.NotSame(opening, shell.SimilarRead);
        held.SetResult();
        await opening;
        var shown = shell.NewAgent.Similar.HasRows;
        slow.SetResult(true);

        Assert.True(shown);
    }, Token);

    // both places of InTurn, held by reads that have not answered
    private TaskCompletionSource<bool> TakeBothTurns(ShellViewModel shell)
    {
        var slow = new TaskCompletionSource<bool>();
        _ = shell.Health.InTurn(() => slow.Task);
        _ = shell.Health.InTurn(() => slow.Task);
        return slow;
    }

    // the list read right at the answer does not have the new session yet: the collector sees it later
    [Fact]
    public Task A_session_the_form_started_is_named_when_a_later_read_lists_it_6113() => UiThread.Run(async () =>
    {
        var shell = await OnAgents();
        var (_, second) = TwoRunning(shell);
        Serve((second.Ref, null));
        await shell.OpenNewAgent(Token);
        await shell.SimilarRead;
        shell.NewAgent.Ticket = "#12";
        await shell.NewAgent.Start(background: true, Token);
        await shell.SimilarRead;
        shell.NewAgent.Ticket = "#12";
        Assert.False(shell.NewAgent.Similar.HasRows);

        var tmux = "sindri-" + Assert.Single(_server.Starts).ActId;
        _server.SessionAnswer = new RouteAnswer(System.Net.HttpStatusCode.OK, AgentsPageFixture.Edited(list => AgentsPageFixture.Row(list, second.Ref)["host"]!["session"] = tmux).ToJsonString());
        await Round(shell);
        Assert.Equal(second.Ref, Assert.Single(shell.NewAgent.Similar.Rows).Ref);

        await Round(shell);   // nothing was typed since the last read, so the ticket's last word is finished and the row is said
        Assert.Contains(Assert.Single(shell.NewAgent.Similar.Rows).Spoken, shell.NewAgent.Similar.Voice.Announcement, StringComparison.Ordinal);
    }, Token);
}
