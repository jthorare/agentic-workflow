using Aw.Kernel.Data;
using Aw.Kernel.Testing;
using Aw.Sindri.Infrastructure;
using Aw.Sindri.Infrastructure.Ledger;
using Aw.Sindri.Infrastructure.Remote;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Ledger;

/// <summary>Migration 'push_address': a paired device of an older ledger is read before the upgrade and after it, and gets no notifications.</summary>
[Lane(TestLane.Integration)]
public sealed class PushAddressMigrationTests : IDisposable
{
    private readonly TempHome _home = new();

    public void Dispose() => _home.Dispose();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_device_of_an_older_ledger_is_read_before_and_after_the_upgrade()
    {
        var previous = Path.Combine(_home.Path, "previous.db");
        var runner = new MigrationRunner(new SqliteConnectionFactory(new SqliteOptions(previous)), new FakeTimeProvider(), backupBeforeUpgrade: false);
        var version = LedgerDatabase.Migrations.Single(static m => string.Equals(m.Name, "push_address", StringComparison.Ordinal)).Version;
        Assert.Equal(39, version);
        Assert.Equal("card_wake_typed", LedgerDatabase.Migrations.Single(static m => m.Version == 38).Name);
        Assert.True((await runner.Migrate(LedgerDatabase.Migrations, Token, targetVersion: version - 1)).IsSuccess);
        Execute(previous, "INSERT INTO paired_devices(id,name,token_hash,paired_at,paired_by) VALUES " +
            "('dev_11111111111111111111111111111111','phone','token-1','2026-01-01T09:00:00.0000000+00:00','human:cli')");
        var home = Path.Combine(_home.Path, "home");
        _ = Directory.CreateDirectory(home);
        File.Copy(previous, Path.Combine(home, "ledger.db"));
        var clock = new FakeTimeProvider(KnownInstants.Epoch);
        using var database = new LedgerDatabase(new SindriSettings(home, Path.Combine(home, "profile.yaml")), clock);
        var store = new SqlitePairedDeviceStore(database, new SequentialIdGenerator(), clock);

        var before = await Read(store);
        Assert.True((await database.Writable(Token)).IsSuccess);
        var after = await Read(store);

        Assert.Equal(("phone", false, "phone", false), before);
        Assert.Equal(before, after);
    }

    // The device as the list shows it and as its credential finds it.
    private static async Task<(string, bool, string, bool)> Read(SqlitePairedDeviceStore store)
    {
        var listed = Assert.Single((await store.Devices(Token)).Value);
        var found = (await store.FindByToken("token-1", Token)).Value;
        Assert.NotNull(found);
        return (listed.Name, listed.Notifications, found.Name, found.Notifications);
    }

    private static void Execute(string path, string sql)
    {
        using var connection = new SqliteConnection($"Data Source={path};Pooling=False");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        _ = command.ExecuteNonQuery();
    }
}
