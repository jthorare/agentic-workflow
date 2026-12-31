using System.Globalization;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Features.Sessions;
using static Aw.Sindri.Tests.Sessions.SessionData;

namespace Aw.Sindri.Tests.Sessions;

/// <summary>
/// On macOS one lsof reads every agent's open files. On a busy Mac it never ends inside its share of a pass, so it goes on and the next pass takes its answer.
/// Time is the harness's fake clock; the read waits until the test lets it go.
/// </summary>
public sealed class CollectorBatchReadTests : IDisposable
{
    private const int Agents = 24;
    private static readonly TimeSpan _budget = TimeSpan.FromMilliseconds(500);

    private readonly BatchTable _table = new();

    public void Dispose() => _table.Dispose();

    private static string Id(int pid) => string.Create(CultureInfo.InvariantCulture, $"aaaaaaaa-0000-4000-8000-{pid:D12}");

    private void Agent(int pid, long ticks = 100, string? id = null) =>
        _ = _table.Table.With(Proc(pid, 1, "codex", argv0: "codex", ticks: ticks), cwd: "/w/api", files: ["/h/.codex/sessions/rollout-" + (id ?? Id(pid)) + ".jsonl"]);

    private CollectorHarness Collector(int agents = Agents)
    {
        foreach (var pid in Enumerable.Range(501, agents))
        {
            Agent(pid);
        }

        return new CollectorHarness(processes: _table);
    }

    /// <summary>One pass whose read of the open files outlasts its share and then ends.</summary>
    private async Task LatePass(CollectorHarness c)
    {
        _table.Hold();
        var before = _table.Files.Count;
        var pass = c.Pass(_budget);
        await _table.Files.Reached(before + 1);
        c.Base.Clock.Advance(_budget);
        _ = await pass;
        _table.Release();
        await c.Discovery.AbandonedSettled();
        c.Base.Clock.Advance(TimeSpan.FromSeconds(2));
    }

    private static int Named(CollectorHarness c) => c.Snapshot.Current!.Sessions.Count(static s => s.IdKnown && s.Cwd is not null);

    [Fact, Trait("Lane", "unit")]
    public async Task All_agents_are_read_in_one_go()
    {
        var c = Collector();

        _ = await c.Pass(_budget);

        Assert.Equal((Agents, Agents, 0), (Named(c), Assert.Single(_table.Asked).Length, _table.Single));
        Assert.Empty(c.Snapshot.Current!.Problems);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_pass_after_a_late_read_has_its_answer_and_reads_nothing_again()
    {
        var c = Collector();
        await LatePass(c);
        Assert.Equal(0, c.Snapshot.Current!.Sessions.Count(static s => s.IdKnown));
        Assert.True(CardAgentProof.Hides(Assert.Single(c.Snapshot.Current.Problems)));

        _ = await c.Pass(_budget);

        Assert.Equal((Agents, 1), (Named(c), _table.Asked.Count));
        Assert.Empty(c.Snapshot.Current!.Problems);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_read_that_is_always_late_is_no_health_problem()
    {
        var c = Collector();
        for (var i = 0; i < 4; i++)
        {
            await LatePass(c);
            Assert.True(Assert.Single(c.Snapshot.Current!.Problems).IsOverrun);
            _ = await c.Pass(_budget);
            Assert.Empty(c.Snapshot.Current!.Problems);
        }
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_late_read_that_still_runs_is_not_begun_again()
    {
        Agent(501);
        _table.Hold();
        var batches = new BatchReads();
        var answers = new LastAnswers();
        answers.Follow(_table.Read(TestContext.Current.CancellationToken).Value);
        var lateRuns = new Dictionary<string, LateRun>(StringComparer.Ordinal);
        List<SessionProblem> problems = [];
        for (var i = 0; i < SessionProblems.LateAfter; i++)
        {
            problems = [];
            var pass = new SourcePass([], lateRuns, _budget, problems, new SpentClock(), TestContext.Current.CancellationToken) { Answers = answers };
            new ProcessReads(pass, _table, batches).Ask([501], [], TestContext.Current.CancellationToken);
            pass.Settle();
        }

        Assert.Contains("open-files source has been too slow since", Assert.Single(problems).Text, StringComparison.Ordinal);
        var running = Assert.Single(batches.Tasks);
        _table.Release();
        await running;
        Assert.Equal(1, _table.Files.Count);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task An_agent_that_started_after_the_late_read_is_read_in_the_same_pass_as_its_answer()
    {
        var c = Collector(agents: 2);
        await LatePass(c);
        Agent(600);

        _ = await c.Pass(_budget);

        Assert.Equal(3, Named(c));
        Assert.Equal([501, 502, 600], _table.Asked[1].Order());
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_late_answer_is_not_given_to_another_process_with_the_same_pid()
    {
        var c = Collector(agents: 1);
        await LatePass(c);
        Agent(501, ticks: 900, id: Id(777));

        _ = await c.Pass(_budget);

        Assert.Equal(SessionId.From(Id(777)), Assert.Single(c.Snapshot.Current!.Sessions).Ref.Id);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_late_answer_that_nobody_waited_for_is_not_used_later()
    {
        var c = Collector(agents: 1);
        await LatePass(c);
        var hook = new FleetStateFile(AgentId.From("codex"), SessionId.From(Id(501)), HookState.Idle, c.Now) { AgentPid = 501, AgentStartTicks = 100, Cwd = "/w/api", Transcript = "/h/t.jsonl" };
        _ = c.Fleet.With(hook);
        _ = await c.Pass(_budget);   // the hook says it all: no read is needed

        _ = c.Fleet.With(hook with { Transcript = null });
        _ = await c.Pass(_budget);

        Assert.Equal(2, _table.Asked.Count);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_read_without_any_answer_is_listed_and_can_hide_a_conversation()
    {
        var c = Collector(agents: 1);
        _table.Silent = true;

        _ = await c.Pass(_budget);

        var row = Assert.Single(c.Snapshot.Current!.Problems);
        Assert.Equal(("open-files", true), (row.Source, CardAgentProof.Hides(row)));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_read_that_throws_is_a_failed_source_and_not_a_slow_one()
    {
        var c = Collector(agents: 1);
        _table.Broken = true;

        _ = await c.Pass(_budget);

        var row = Assert.Single(c.Snapshot.Current!.Problems);
        Assert.Equal(("open-files", false, "The open-files source couldn't be read in the last pass"), (row.Source, row.IsOverrun, row.Text));
        Assert.True(CardAgentProof.Hides(row));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task An_agent_whose_hook_names_its_transcript_is_not_read()
    {
        var c = Collector(agents: 2);
        _ = c.Fleet.With(new FleetStateFile(AgentId.From("codex"), SessionId.From(Id(501)), HookState.Idle, c.Now) { AgentPid = 501, AgentStartTicks = 100, Cwd = "/w/api", Transcript = "/h/t.jsonl" });

        _ = await c.Pass(_budget);

        Assert.Equal([502], Assert.Single(_table.Asked));
        Assert.Equal(2, Named(c));
    }

    /// <summary>A clock whose every wait is over at once, so a read that still runs is always late.</summary>
    private sealed class SpentClock : TimeProvider
    {
        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            callback(state);
            return new Rung();
        }

        private sealed class Rung : ITimer
        {
            public bool Change(TimeSpan dueTime, TimeSpan period) => false;

            public void Dispose()
            {
            }

            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
    }
}
