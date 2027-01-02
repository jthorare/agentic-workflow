using Aw.Kernel.Testing;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Infrastructure;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Infrastructure.Ledger;
using Aw.Sindri.Infrastructure.Workflow;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Launch;
using Aw.Sindri.Tests.Ledger;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Launch;

[Lane(TestLane.Integration)]
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
public sealed class CardStageLaunchTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Exit_uses_the_previous_stage_only_for_the_exact_latest_move(bool moveBeforeDispatch)
    {
        using var home = new TempHome();
        var clock = new FakeTimeProvider(KnownInstants.Epoch);
        var settings = new SindriSettings(home.Path, Path.Combine(home.Path, "profile.yaml"));
        using var database = new LedgerDatabase(settings, clock);
        var cancellation = TestContext.Current.CancellationToken;
        Assert.True((await database.Writable(cancellation)).IsSuccess);
        using var connection = new SqliteConnection($"Data Source={settings.LedgerPath};Pooling=False");
        connection.Open();
        Seed(connection);
        var host = new FakeSessionHost();
        var parts = new LauncherParts(new AgentCatalog([AgentEntries.ClaudeCode]), _ => host, new FakeTerminalViewer(), new LauncherOptions(home.Path), clock)
        {
            ResolveBin = static (_, _) => ValueTask.FromResult<string?>(null),
        };
        var stages = new CardStageLaunches(database);
        if (moveBeforeDispatch)
        {
            var racing = new Launcher(parts with { Approved = _ => MoveDuringApproval(connection) }, stages.Check);
            await Refused(racing, Request(home.Path, "flow@1:1"));
            Assert.Empty(host.Started);
            return;
        }

        await CheckOwners(home.Path, connection, host, new Launcher(parts, stages.Check), stages);
    }

    [Theory]
    [InlineData("starting")]
    [InlineData("live")]
    [InlineData("paused")]
    [InlineData("stopping")]
    public async Task One_card_never_gets_two_agents_also_not_while_a_row_is_paused(string first)
    {
        using var home = new TempHome();
        var clock = new FakeTimeProvider(KnownInstants.Epoch);
        var settings = new SindriSettings(home.Path, Path.Combine(home.Path, "profile.yaml"));
        using var database = new LedgerDatabase(settings, clock);
        var cancellation = TestContext.Current.CancellationToken;
        Assert.True((await database.Writable(cancellation)).IsSuccess);
        using var connection = new SqliteConnection($"Data Source={settings.LedgerPath};Pooling=False");
        connection.Open();
        Seed(connection);
        var host = new FakeSessionHost();
        var parts = new LauncherParts(new AgentCatalog([AgentEntries.ClaudeCode]), _ => host, new FakeTerminalViewer(), new LauncherOptions(home.Path), clock)
        {
            ResolveBin = static (_, _) => ValueTask.FromResult<string?>(null),
        };
        var launcher = new Launcher(parts, new CardStageLaunches(database).Check);
        _ = Assert.IsType<StartedLaunch>(await launcher.Launch(Request(home.Path, "flow@1:1"), cancellation));
        using (var command = connection.CreateCommand())
        {
            command.CommandText = "UPDATE card_stage_session SET state=$state";
            _ = command.Parameters.AddWithValue("$state", first);
            Assert.Equal(1, command.ExecuteNonQuery());
        }

        // Another stage of the same card: a slot of its own, but not a seat of its own.
        var second = await launcher.Launch(Request(home.Path, "flow@1:2"), cancellation);

        Assert.Equal("SND-LAUNCH-020", Assert.IsType<FailedLaunch>(second).Error.Code);
        _ = Assert.Single(host.Started);
    }

    // Why the product launcher gets no CardStageLaunches yet: nothing sends a later turn to the stage's session, so a second
    // agent node of one bound run waits on a slot that never frees, even after the first agent exited. The follow-up that
    // delivers turns changes this expectation and wires the check in.
    [Fact]
    public async Task A_second_agent_node_of_a_bound_run_has_no_way_in_yet()
    {
        using var home = new TempHome();
        var clock = new FakeTimeProvider(KnownInstants.Epoch);
        var settings = new SindriSettings(home.Path, Path.Combine(home.Path, "profile.yaml"));
        using var database = new LedgerDatabase(settings, clock);
        var cancellation = TestContext.Current.CancellationToken;
        Assert.True((await database.Writable(cancellation)).IsSuccess);
        using var connection = new SqliteConnection($"Data Source={settings.LedgerPath};Pooling=False");
        connection.Open();
        Seed(connection);
        var parts = new LauncherParts(new AgentCatalog([AgentEntries.ClaudeCode]), static _ => new FakeSessionHost(), new FakeTerminalViewer(), new LauncherOptions(home.Path), clock)
        {
            ResolveBin = static (_, _) => ValueTask.FromResult<string?>(null),
        };
        var launcher = new Launcher(parts, new CardStageLaunches(database).Check);
        var first = Request(home.Path, "flow@1:2");
        _ = Assert.IsType<StartedLaunch>(await launcher.Launch(first, cancellation));
        CheckLifecycleStarted(connection, first);
        Append(connection, "ended", "session.ended", "json_object('launchId',$launch,'reason','exit')", first);

        var second = await launcher.Launch(Request(home.Path, "flow@1:2", node: "review"), cancellation);

        Assert.Equal("SND-LAUNCH-020", Assert.IsType<FailedLaunch>(second).Error.Code);
    }

    private static ValueTask<AgentSettings?> MoveDuringApproval(SqliteConnection connection)
    {
        Move(connection, 3, "In Progress");
        return ValueTask.FromResult<AgentSettings?>(null);
    }

    private static async Task CheckOwners(string home, SqliteConnection connection, FakeSessionHost host, Launcher launcher, CardStageLaunches stages)
    {
        var cancellation = TestContext.Current.CancellationToken;
        var card = BoardCardId.From("c");
        Assert.True((await stages.ChatStage(card, "In Progress", 2, cancellation)).IsError);
        Assert.Equal("In Review", (await stages.ChatStage(card, "In Review", 2, cancellation)).Value);
        var exit = Request(home, "flow@1:1");
        var enter = Request(home, "flow@1:2");
        _ = Assert.IsType<StartedLaunch>(await launcher.Launch(exit, cancellation));
        CheckLifecycle(connection, exit);
        Append(connection, "ended", "session.ended", "json_object('launchId',$launch,'reason','exit')", exit);
        _ = Assert.IsType<StartedLaunch>(await launcher.Launch(enter, cancellation));
        Assert.Equal("SND-LAUNCH-020", Assert.IsType<FailedLaunch>(await launcher.Launch(Request(home, "flow@1:3"), cancellation)).Error.Code);
        Assert.Equal(2, host.Started.Count);
        Move(connection, 10, "In Progress");
        await Refused(launcher, exit);
        Move(connection, 11, "In Review");
        await Refused(launcher, exit);
        await Refused(launcher, enter);
        Assert.True((await stages.ChatStage(card, "In Review", 2, cancellation)).IsError);
        Assert.Equal(2, host.Started.Count);
    }

    private static void CheckLifecycle(SqliteConnection connection, LaunchRequest exit)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT stage_id FROM card_stage_session WHERE launch_id=$launch";
        _ = command.Parameters.AddWithValue("$launch", exit.Launch.Value);
        Assert.Equal("In Progress", command.ExecuteScalar());
        CheckLifecycleStarted(connection, exit);
    }

    private static void CheckLifecycleStarted(SqliteConnection connection, LaunchRequest launch)
    {
        Append(connection, "started", "launch.started", "json_object('launchId',$launch,'sessionId','provider-1')", launch);
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT state || '/' || provider_session FROM card_stage_session WHERE launch_id=$launch";
        _ = command.Parameters.AddWithValue("$launch", launch.Launch.Value);
        Assert.Equal("live/provider-1", command.ExecuteScalar());
    }

    private static void Append(SqliteConnection connection, string id, string type, string payload, LaunchRequest launch)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "INSERT INTO events(id,type,schema_version,occurred_at,actor,tenant,ring,correlation_id,epoch,idempotency_key,payload_json) " +
            $"VALUES ('{id}','{type}',1,'2026-11-01T08:00:00.0000000Z','service:host','local',0,'launch',1,'{id}:'||$launch,{payload})";
        _ = command.Parameters.AddWithValue("$launch", launch.Launch.Value);
        _ = command.ExecuteNonQuery();
    }

    private static async Task Refused(Launcher launcher, LaunchRequest request)
    {
        var refused = Assert.IsType<FailedLaunch>(await launcher.Launch(request, TestContext.Current.CancellationToken));
        Assert.Equal("SND-CARD-409", refused.Error.Code);
    }

    private static LaunchRequest Request(string home, string run, string node = "build")
    {
        var address = NodeRunAddress.Of(WorkflowRunId.From(run), NodeId.From(node));
        return A.LaunchRequest().WithLaunch(address.Launch()).InDirectory(home).Unattended(new StepArgs(Model: null, Policy: null, new StepRef("build", "agent"))).Build() with { Node = address };
    }

    private static void Seed(SqliteConnection connection)
    {
        Move(connection, 1, "In Progress");
        Move(connection, 2, "In Review");
        using var command = connection.CreateCommand();
        command.CommandText =
            "INSERT INTO workflow_run(id,workflow_id,revision,trigger,status,started_at) " +
            "SELECT id,'WF-00000000000000000000000000000001',1, " +
            "json_object('kind','board_binding','cardId','c','payload',json_object('cardId','c'), " +
            "'column',stage,'destination','In Review','event',action,'moveSeq',2), " +
            "'running','2026-11-01T08:00:00.0000000Z' " +
            "FROM (SELECT 'flow@1:1' id, 'In Progress' stage, 'exit' action " +
            "UNION ALL SELECT 'flow@1:2','In Review','enter' " +
            "UNION ALL SELECT 'flow@1:3','In Progress','exit') ";
        _ = command.ExecuteNonQuery();
    }

    private static void Move(SqliteConnection connection, long seq, string column)
    {
        using var command = connection.CreateCommand();
        command.CommandText =
            "INSERT INTO events(seq,id,type,schema_version,occurred_at,actor,tenant,ring,correlation_id,epoch,idempotency_key,payload_json) " +
            "VALUES ($seq,$seq,'board.card.moved',1,'2026-11-01T08:00:00.0000000Z','human:cli','local',0,'move',1,$seq, " +
            "json_object('card','c','column',$column,'version',$seq)) ";
        _ = command.Parameters.AddWithValue("$seq", seq);
        _ = command.Parameters.AddWithValue("$column", column);
        _ = command.ExecuteNonQuery();
    }
}
