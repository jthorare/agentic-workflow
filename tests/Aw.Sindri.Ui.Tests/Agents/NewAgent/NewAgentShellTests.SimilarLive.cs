using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Agents.Page;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Agents;
using Aw.Sindri.Ui.ViewModels.Shell;

namespace Aw.Sindri.Ui.Tests.Agents.NewAgent;

/// <summary>The warning about running sessions while the form stays open (issue 6113): a session that starts, ends or changes is noticed with no new open.</summary>
public sealed partial class NewAgentShellTests
{
    private long _sequence = 900;

    [Fact]
    public Task A_session_that_starts_while_the_form_is_open_is_named_6113() => UiThread.Run(async () =>
    {
        var shell = await OnAgents();
        var (_, second) = TwoRunning(shell);
        Serve((second.Ref, null));
        await OpenOn(shell, second.Id);
        Assert.False(shell.NewAgent.Similar.HasRows);

        Serve();
        await Round(shell);

        Assert.Equal(second.Ref, Assert.Single(shell.NewAgent.Similar.Rows).Ref);
        Assert.Contains(Assert.Single(shell.NewAgent.Similar.Rows).Spoken, shell.NewAgent.Similar.Voice.Announcement, StringComparison.Ordinal);
    }, Token);

    [Fact]
    public Task A_session_that_ends_while_the_form_is_open_is_named_no_longer_6113() => UiThread.Run(async () =>
    {
        var shell = await OnAgents();
        var (_, second) = TwoRunning(shell);
        Serve();
        await OpenOn(shell, second.Id);
        Assert.True(shell.NewAgent.Similar.HasRows);

        Serve((second.Ref, null));
        await Round(shell);

        Assert.False(shell.NewAgent.Similar.HasRows);
    }, Token);

    [Fact]
    public Task The_last_live_session_that_ends_leaves_no_warning_6113() => UiThread.Run(async () =>
    {
        var shell = await OnAgents();
        var (_, second) = TwoRunning(shell);
        Serve();
        await OpenOn(shell, second.Id);

        _server.SessionAnswer = new RouteAnswer(System.Net.HttpStatusCode.OK, AgentsPageFixture.Edited(list => list["sessions"]!.AsArray().Clear()).ToJsonString());
        await Round(shell);

        Assert.False(shell.NewAgent.Similar.HasRows);
    }, Token);

    [Fact]
    public Task A_session_that_ends_with_no_event_is_noticed_at_the_next_beat_6113() => UiThread.Run(async () =>
    {
        var shell = await OnAgents();
        var (_, second) = TwoRunning(shell);
        Serve();
        await OpenOn(shell, second.Id);

        Serve((second.Ref, null));
        await Advance(HealthViewModel.PingEvery, () => !shell.NewAgent.Similar.HasRows);

        Assert.False(shell.NewAgent.Similar.HasRows);
    }, Token);

    [Fact]
    public Task A_stream_that_is_lost_and_comes_back_reads_the_sessions_again_6113() => UiThread.Run(async () =>
    {
        var shell = await OnAgents();
        var (_, second) = TwoRunning(shell);
        Serve((second.Ref, null));
        await OpenOn(shell, second.Id);

        _server.Drop();
        Serve();
        var lost = _clock.GetUtcNow();
        for (var step = 0; step < 4 && !shell.NewAgent.Similar.HasRows; step++)
        {
            await Advance(HealthViewModel.RetryEvery, () => true);
            for (var turn = 0; turn < 25; turn++)
            {
                await Task.Yield();
            }
        }

        Assert.True(_clock.GetUtcNow() - lost < HealthViewModel.PingEvery);

        Assert.Equal(second.Ref, Assert.Single(shell.NewAgent.Similar.Rows).Ref);
    }, Token);

    [Fact]
    public Task A_change_of_another_session_keeps_the_row_and_says_nothing_again_6113() => UiThread.Run(async () =>
    {
        var shell = await OnAgents();
        var (first, second) = TwoRunning(shell);
        Serve();
        await OpenOn(shell, second.Id);
        var row = Assert.Single(shell.NewAgent.Similar.Rows);
        var said = 0;
        shell.NewAgent.Similar.Voice.PropertyChanged += (_, _) => said++;

        Serve((first.Ref, null));
        await Round(shell);

        Assert.Same(row, Assert.Single(shell.NewAgent.Similar.Rows));
        Assert.Equal(0, said);
    }, Token);

    [Fact]
    public Task A_named_session_that_changes_state_keeps_its_row_and_says_nothing_again_6113() => UiThread.Run(async () =>
    {
        var shell = await OnAgents();
        var (_, second) = TwoRunning(shell);
        Serve((second.Ref, "running"));
        await OpenOn(shell, second.Id);
        var row = Assert.Single(shell.NewAgent.Similar.Rows);
        var said = 0;
        shell.NewAgent.Similar.Voice.PropertyChanged += (_, _) => said++;

        Serve((second.Ref, "idle"));
        await Round(shell);

        Assert.Same(row, Assert.Single(shell.NewAgent.Similar.Rows));
        Assert.EndsWith("Idle", row.Detail, StringComparison.Ordinal);
        Assert.Equal(0, said);
    }, Token);

    [Fact]
    public Task A_closed_form_reads_nothing_for_the_warning_6113() => UiThread.Run(async () =>
    {
        var shell = await OnAgents();
        var (_, second) = TwoRunning(shell);
        Serve();
        await OpenOn(shell, second.Id);
        shell.NewAgent.Close();
        var read = shell.SimilarRead;

        await Round(shell);

        Assert.Same(read, shell.SimilarRead);
    }, Token);

    [Fact]
    public Task The_session_a_start_makes_is_not_named_while_the_start_runs_6113() => UiThread.Run(async () =>
    {
        var shell = await OnAgents();
        var (_, second) = TwoRunning(shell);
        Serve((second.Ref, null));
        await OpenOn(shell, second.Id);
        var held = new TaskCompletionSource();
        _server.StartHeld = held.Task;
        var start = shell.NewAgent.Start(background: true, Token);

        Serve();
        await Round(shell);
        var during = shell.NewAgent.Similar.HasRows;
        held.SetResult();
        await start;

        Assert.False(during);
    }, Token);

    [Fact]
    public Task A_board_whose_read_fails_keeps_its_last_good_row_6113() => UiThread.Run(async () =>
    {
        var shell = await OnAgents();
        var (_, second) = TwoRunning(shell);
        Serve();
        await OpenOn(shell, second.Id);
        var row = Assert.Single(shell.NewAgent.Similar.Rows);

        _server.BrokenBoard = "repo:o:sindri";
        await Round(shell);

        Assert.Same(row, Assert.Single(shell.NewAgent.Similar.Rows));
    }, Token);

    [Fact]
    public Task A_session_list_with_a_problem_keeps_the_rows_it_left_out_6113() => UiThread.Run(async () =>
    {
        var shell = await OnAgents();
        var (_, second) = TwoRunning(shell);
        Serve();
        await OpenOn(shell, second.Id);

        var problems = AgentsPageFixture.Golden("sessions", "problems-source-failed")["problems"]!.DeepClone();
        _server.SessionAnswer = new RouteAnswer(System.Net.HttpStatusCode.OK, AgentsPageFixture.Edited(list =>
        {
            AgentsPageFixture.Remove(list, second.Ref);
            list["problems"] = problems;
        }).ToJsonString());
        await Round(shell);

        Assert.Equal(second.Ref, Assert.Single(shell.NewAgent.Similar.Rows).Ref);
    }, Token);

    [Fact]
    public Task A_number_still_being_typed_is_not_said_6113() => UiThread.Run(async () =>
    {
        var shell = await OnAgents();
        var (first, second) = TwoRunning(shell);
        _server.SeedBoards(new ComposedBoardView(
            new BoardRowView("repo:o:sindri", "sindri", [], Repo: "o/sindri"),
            [Card("c1", "GH-1", first.Id), Card("c2", "GH-12", second.Id)],
            [],
            LeftBehind: 0));
        await shell.OpenNewAgent(Token);
        await shell.SimilarRead;
        shell.NewAgent.SetRepos([new RepoChoice("sindri", Onboarded: true)], new NewAgentDefaults("sindri", Agent: null));
        shell.NewAgent.Repo = shell.NewAgent.Repos[0];
        var voice = shell.NewAgent.Similar.Voice;

        shell.NewAgent.Ticket = "#1";
        var atOne = voice.Announcement;
        shell.NewAgent.Ticket = "#12";
        var atTwelve = voice.Announcement;
        shell.NewAgent.Similar.SayAll();

        Assert.Equal((Labels.NewAgentSimilarHeading, Labels.NewAgentSimilarHeading), (atOne, atTwelve));
        Assert.Contains(Assert.Single(shell.NewAgent.Similar.Rows).Spoken, voice.Announcement, StringComparison.Ordinal);
    }, Token);

    [Fact]
    public Task A_re_read_of_the_warning_reads_two_boards_at_a_time_6113() => UiThread.Run(async () =>
    {
        var shell = await OnAgents();
        var (first, _) = TwoRunning(shell);
        _server.SeedBoards(Linked("a", "ABC-7", first.Id), Linked("b", "ABC-7", first.Id), Linked("c", "ABC-7", first.Id));
        await shell.OpenNewAgent(Token);
        await shell.SimilarRead;
        var held = new TaskCompletionSource();
        foreach (var repo in new[] { "a", "b", "c" })
        {
            _server.HoldBoardCall("get repo:o:" + repo, held.Task);
        }

        int Gets() => _server.BoardCallLog.Count(c => c.StartsWith("get repo:o:", StringComparison.Ordinal));
        var before = Gets();
        _server.Push(A.Event(++_sequence, "session.ended"));
        await Advance(HealthViewModel.RefreshEvery, () => Gets() >= before + 2);
        var reading = Gets() - before;
        held.SetResult();
        await shell.SimilarRead;

        Assert.Equal(2, reading);
    }, Token);

    // the form open on ABC-7, which the sindri board links to this session
    private async Task OpenOn(ShellViewModel shell, string session)
    {
        _server.SeedBoards(Linked("sindri", "ABC-7", session));
        shell.NewAgent.Prompt = "take ABC-7";
        await shell.OpenNewAgent(Token);
        await shell.SimilarRead;
    }

    // the golden list; a session given with no state is left out, one with a state has it
    private void Serve(params (string Ref, string? State)[] changes)
    {
        var list = AgentsPageFixture.Edited(list =>
        {
            foreach (var (reference, state) in changes)
            {
                if (state is null)
                {
                    AgentsPageFixture.Remove(list, reference);
                }
                else
                {
                    AgentsPageFixture.Row(list, reference)["state"] = state;
                }
            }
        });
        _server.SessionAnswer = new RouteAnswer(System.Net.HttpStatusCode.OK, list.ToJsonString());
    }

    // one event, and the round of re-reads it causes; the clock passes the pause between two rounds first
    private async Task Round(ShellViewModel shell)
    {
        _clock.Advance(HealthViewModel.RefreshEvery);
        var rounds = shell.Health.ViewReads;
        _server.Push(A.Event(++_sequence, "session.ended"));
        await ShellWait.Until(shell, () => shell.Health.ViewReads > rounds, Token);
    }

    // the follower sets its waits on this thread, so each step gives it a turn before the clock moves again
    private async Task Advance(TimeSpan step, Func<bool> until)
    {
        var turns = 0;
        do
        {
            _clock.Advance(step);
            await Task.Yield();
        }
        while (++turns < 100 && !until());
    }
}
