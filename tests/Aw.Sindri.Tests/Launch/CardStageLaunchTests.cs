using Aw.Kernel.Testing;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Infrastructure;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Infrastructure.Ledger;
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
    [Fact]
    public async Task Exit_uses_the_previous_stage_only_for_the_exact_latest_move()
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
        var launcher = new Launcher(parts, stages);
        var card = BoardCardId.From("c");
        Assert.True((await stages.ChatStage(card, "In Progress", 2, cancellation)).IsError);
        Assert.Equal("In Review", (await stages.ChatStage(card, "In Review", 2, cancellation)).Value);
        var exit = Request(home.Path, "flow@1:1");
        var enter = Request(home.Path, "flow@1:2");
        Assert.IsType<StartedLaunch>(await launcher.Launch(exit, cancellation));
        Assert.IsType<StartedLaunch>(await launcher.Launch(enter, cancellation));
        Assert.Equal("SND-LAUNCH-020", Assert.IsType<FailedLaunch>(await launcher.Launch(Request(home.Path, "flow@1:3"), cancellation)).Error.Code);
        Assert.Equal(2, host.Started.Count);
        Move(connection, 3, "In Progress");
        await Refused(launcher, exit);
        Move(connection, 4, "In Review");
        await Refused(launcher, exit);
        await Refused(launcher, enter);
        Assert.True((await stages.ChatStage(card, "In Review", 2, cancellation)).IsError);
        Assert.Equal(2, host.Started.Count);
    }

    private static async Task Refused(Launcher launcher, LaunchRequest request)
    {
        var refused = Assert.IsType<FailedLaunch>(await launcher.Launch(request, TestContext.Current.CancellationToken));
        Assert.Equal("SND-CARD-409", refused.Error.Code);
    }

    private static LaunchRequest Request(string home, string run)
    {
        var node = NodeRunAddress.Of(WorkflowRunId.From(run), NodeId.From("build"));
        return A.LaunchRequest().WithLaunch(node.Launch()).InDirectory(home).Unattended(new StepArgs(null, null, new StepRef("build", "agent"))).Build() with { Node = node };
    }

    private static void Seed(SqliteConnection connection)
    {
        Move(connection, 1, "In Progress");
        Move(connection, 2, "In Review");
        using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO workflow_run(id,workflow_id,revision,trigger,status,started_at)
            SELECT id,'WF-00000000000000000000000000000001',1,
              json_object('kind','board_binding','cardId','c','payload',json_object('cardId','c'),
                'column',stage,'destination','In Review','event',action,'moveSeq',2),
              'running','2026-11-01T08:00:00.0000000Z'
            FROM (SELECT 'flow@1:1' id, 'In Progress' stage, 'exit' action
                  UNION ALL SELECT 'flow@1:2','In Review','enter'
                  UNION ALL SELECT 'flow@1:3','In Progress','exit')
            """;
        _ = command.ExecuteNonQuery();
    }

    private static void Move(SqliteConnection connection, long seq, string column)
    {
        using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO events(seq,id,type,schema_version,occurred_at,actor,tenant,ring,correlation_id,epoch,idempotency_key,payload_json)
            VALUES ($seq,$seq,'board.card.moved',1,'2026-11-01T08:00:00.0000000Z','human:cli','local',0,'move',1,$seq,
                    json_object('card','c','column',$column,'version',$seq))
            """;
        _ = command.Parameters.AddWithValue("$seq", seq);
        _ = command.Parameters.AddWithValue("$column", column);
        _ = command.ExecuteNonQuery();
    }
}
