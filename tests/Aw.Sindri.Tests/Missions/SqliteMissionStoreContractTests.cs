using Aw.Kernel.Testing;
using Aw.Sindri.Core.Missions;
using Aw.Sindri.Features.Missions;
using Aw.Sindri.Host.Missions;
using Aw.Sindri.Infrastructure;
using Aw.Sindri.Infrastructure.Ledger;
using Aw.Sindri.Infrastructure.Workflow;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.Ledger;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Missions;

[Lane(TestLane.Integration)]
public sealed class SqliteMissionStoreContractTests : MissionStoreContract, IDisposable
{
    private readonly TempHome _home = new();
    private readonly LedgerDatabase _database;
    private readonly SqliteConnection _connection;

    public SqliteMissionStoreContractTests()
    {
        var settings = new SindriSettings(_home.Path, Path.Combine(_home.Path, "profile.yaml"));
        _database = new LedgerDatabase(settings, new FakeTimeProvider());
        _connection = new SqliteConnection($"Data Source={settings.LedgerPath};Pooling=False");
    }

    public void Dispose()
    {
        _connection.Dispose();
        _database.Dispose();
        _home.Dispose();
    }

    protected override IMissionStore Create() => new SqliteMissionStore(_database, new SequentialIdGenerator());

    [Fact]
    public async Task Import_stores_the_plan_and_both_cards_on_the_returned_mission()
    {
        var request = Packet();
        var service = new ImportMissionService(new MissionPlanReader(), Create());

        var result = await service.Handle(request, TestContext.Current.CancellationToken);

        Assert.True(result.IsSuccess);
        _connection.Open();
        Assert.Equal(result.Value.MissionId.Value, Scalar("SELECT mission_id FROM missions WHERE goal='Two stages' AND current_revision=1"));
        Assert.Equal(request.PlanFiles["plan/decisions.json"], Scalar("SELECT decisions_json FROM missions"));
        Assert.Equal(request.PlanFiles["plan/tasks.json"], Scalar("SELECT tasks_json FROM mission_revisions WHERE revision=1"));
        Assert.Equal(2L, Scalar("SELECT count(*) FROM mission_cards"));
        Assert.Equal("# Stage 1", Scalar("SELECT card_text FROM mission_cards WHERE stage_id='S1' AND merge_suggest='auto' AND merge='me'"));
        Assert.Equal("# Stage 2", Scalar("SELECT card_text FROM mission_cards WHERE stage_id='S2'"));
    }

    [Fact]
    public async Task Failure_on_the_second_card_rolls_back_the_whole_import()
    {
        var cancellation = TestContext.Current.CancellationToken;
        Assert.True((await _database.Writable(cancellation)).IsSuccess);
        _connection.Open();
        using var command = _connection.CreateCommand();
        command.CommandText = """CREATE TRIGGER refuse_second BEFORE INSERT ON mission_cards WHEN NEW.stage_id='S2' BEGIN SELECT RAISE(ABORT, 'refused second card'); END;""";
        _ = command.ExecuteNonQuery();
        var service = new ImportMissionService(new MissionPlanReader(), Create());

        var result = await service.Handle(Packet(), cancellation);

        Assert.True(result.IsError);
        Assert.StartsWith("SND-LEDGER-", result.Error.Code, StringComparison.Ordinal);
        Assert.Equal(0L, Scalar("SELECT count(*) FROM missions"));
        Assert.Equal(0L, Scalar("SELECT count(*) FROM mission_revisions"));
        Assert.Equal(0L, Scalar("SELECT count(*) FROM mission_cards"));
    }

    private static ImportMissionRequest Packet() => MissionPacketFixture.Request(
        MissionPacketFixture.Task("S1", "", "\"src/a.cs\""),
        MissionPacketFixture.Task("S2", "\"S1\"", "\"src/b.cs\""),
        mergeSuggest: "auto");

    private object? Scalar(string sql)
    {
        using var command = _connection.CreateCommand();
        command.CommandText = sql;
        return command.ExecuteScalar();
    }
}
