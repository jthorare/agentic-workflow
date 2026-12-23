using Aw.Kernel;
using Aw.Kernel.Data;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Timers;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Infrastructure;
using Aw.Sindri.Infrastructure.Ledger;
using Aw.Sindri.Infrastructure.Workflow;
using Aw.Sindri.Infrastructure.Workflows;
using Aw.Sindri.Tests.Ledger;
using Microsoft.Extensions.Time.Testing;
using Temporalio.Testing;

namespace Aw.Sindri.Tests.Timers;

public sealed class ReceiptsAndTimersTests : IDisposable
{
    private readonly TempHome _home = new();
    private readonly LedgerDatabase _database;
    private readonly SqliteCommandReceipts _receipts;
    private readonly SqliteWorkflowTimers _timers;
    private static readonly WorkflowRunId _run = WorkflowRunId.From("demo@1:1");
    private static readonly NodeId _node = NodeId.From("ship");

    public ReceiptsAndTimersTests()
    {
        var clock = new FakeTimeProvider();
        _database = new LedgerDatabase(new SindriSettings(_home.Path, Path.Combine(_home.Path, "profile.yaml")), clock);
        _receipts = new SqliteCommandReceipts(_database, clock);
        _timers = new SqliteWorkflowTimers(_database, clock);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        _database.Dispose();
        _home.Dispose();
    }

    [Fact, Trait("Lane", "integration")]
    public async Task The_receipt_is_started_before_the_process_runs_and_a_second_execution_runs_nothing()
    {
        var inner = new Probe(Status);
        var gate = new ReceiptedCommandGate(inner, _receipts);
        CommandReceiptScope.Enter(_run, _node, 0);
        var ask = new CommandGateAsk(["true"], "/tmp", TimeSpan.FromSeconds(5));

        var first = await gate.Run(ask, Token);
        var second = await gate.Run(ask, Token);

        Assert.True(first.IsSuccess);
        Assert.Equal("started", inner.Seen);
        Assert.True(second.IsError);
        Assert.Equal(1, inner.Calls);
        Assert.Equal("succeeded", await Status());
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_started_receipt_left_behind_becomes_unknown_interrupted()
    {
        Assert.True((await _receipts.Begin(new CommandStep(_run, _node, 0), "true", "/tmp", Token)).Value);

        Assert.Equal(1, (await _receipts.InterruptAll(Token)).Value);

        Assert.Equal("unknown_interrupted", await Status());
    }

    [Fact, Trait("Lane", "integration")]
    public async Task The_same_timer_id_is_stored_once_and_keeps_its_launch_open_until_it_fires()
    {
        var first = (await _timers.Add(Timer("one"), Token)).Value;
        var again = (await _timers.Add(Timer("two"), Token)).Value;

        Assert.Equal("one", again.Note);
        Assert.Equal(first.FireAt, again.FireAt);
        Assert.True((await _timers.IsArmedFor(first.Launch, Token)).Value);
        Assert.True((await _timers.SetState(first.Id, WorkflowTimer.Fired, detail: null, Token)).IsSuccess);
        Assert.False((await _timers.IsArmedFor(first.Launch, Token)).Value);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_live_typable_session_gets_one_line()
    {
        var timer = (await _timers.Add(Timer("check CI"), Token)).Value;
        var nudges = new Typed();
        var activities = new AgentTimerActivities(_timers, null!, null!, nudges, null!, null!);

        var typed = await new ActivityEnvironment().RunAsync(() => activities.PromptAsync(timer.Id.Value, timer.Launch.Value));

        Assert.True(typed);
        Assert.Equal(["Sindri timer fired: check CI Continue your step."], nudges.Lines);
        Assert.Equal(WorkflowTimer.Prompted, (await _timers.Get(timer.Id, Token)).Value!.State);
    }

    [Fact, Trait("Lane", "unit")]
    public void The_follow_up_launch_of_a_timer_is_always_the_same_and_differs_from_the_first()
    {
        var address = NodeRunAddress.Of(_run, _node);

        Assert.Equal(address.FollowUp(WorkflowTimerId.From("tmr_a")), address.FollowUp(WorkflowTimerId.From("tmr_a")));
        Assert.NotEqual(address.FollowUp(WorkflowTimerId.From("tmr_a")), address.FollowUp(WorkflowTimerId.From("tmr_b")));
        Assert.NotEqual(address.Launch(), address.FollowUp(WorkflowTimerId.From("tmr_a")));
    }

    private async Task<string?> Status() => (await RecipeSessions.Read(_database, LedgerDatabase.ReceiptsAndTimersVersion, empty: null, async ValueTask<Result<string?>> (session, token) =>
    {
        var found = await RecipeSessions.List(session, new SqlStatement("SELECT status FROM command_gate_receipts"), Text.Instance, token);
        return found.IsError ? found.Error : Results.Success(found.Value.Count == 0 ? null : found.Value[0]);
    }, Token)).Value;

    private static WorkflowTimer Timer(string note) => new()
    {
        Id = WorkflowTimerId.From("tmr_1"),
        Run = _run,
        Node = _node,
        ItemIndex = 0,
        Key = "k",
        Note = note,
        FireAt = new DateTimeOffset(2026, 12, 20, 9, 0, 0, TimeSpan.Zero),
        State = WorkflowTimer.Armed,
        Launch = NodeRunAddress.Of(_run, _node).Launch(),
        ArmedBy = "owner",
    };

    private sealed class Text : IRowMapper<string>
    {
        public static readonly Text Instance = new();

        public string Map(Microsoft.Data.Sqlite.SqliteDataReader reader) => reader.GetString(0);
    }

    private sealed class Probe(Func<Task<string?>> read) : ICommandGatePort
    {
        public int Calls { get; private set; }

        public string? Seen { get; private set; }

        public async ValueTask<Result<CommandGateRun>> Run(CommandGateAsk ask, CancellationToken cancellationToken)
        {
            Calls++;
            Seen = await read();
            return new CommandGateRun(0, string.Empty, string.Empty);
        }
    }

    private sealed class Typed : ISessionNudges
    {
        public List<string> Lines { get; } = [];

        public ValueTask<bool> Send(LaunchId launch, string text, CancellationToken cancellationToken)
        {
            Lines.Add(text);
            return ValueTask.FromResult(true);
        }

        public ValueTask<NudgeSent> TrySend(LaunchId launch, string text, CancellationToken cancellationToken) => throw new NotSupportedException("a timer waits its turn");
    }
}
