using Aw.Kernel.Testing;
using Aw.Sindri.Core.Remote;
using Aw.Sindri.Infrastructure;
using Aw.Sindri.Infrastructure.Ledger;
using Aw.Sindri.Infrastructure.Remote;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.Ledger;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Remote;

/// <summary>The pairing and revoke contract against the ledger file (migration 28), and what that file holds of a code and a credential: their hashes only.</summary>
[Lane(TestLane.Integration)]
public sealed class SqlitePairedDeviceStoreContractTests : PairedDeviceStoreContract, IDisposable
{
    private readonly TempHome _home = new();
    private readonly FakeTimeProvider _clock = new(KnownInstants.Epoch);
    private readonly LedgerDatabase _database;

    public SqlitePairedDeviceStoreContractTests()
    {
        _database = new LedgerDatabase(new SindriSettings(_home.Path, Path.Combine(_home.Path, "profile.yaml")), _clock);
    }

    public void Dispose()
    {
        _database.Dispose();
        _home.Dispose();
    }

    protected override IPairedDeviceStore Create() => new SqlitePairedDeviceStore(_database, new SequentialIdGenerator(), _clock);

    protected override void Advance(TimeSpan by) => _clock.Advance(by);

    [Fact]
    public void The_migration_that_makes_the_tables_is_number_33_and_named_paired_devices() =>
        Assert.Contains(LedgerDatabase.Migrations, static m => m.Version == 33 && string.Equals(m.Name, "paired_devices", StringComparison.Ordinal));

    [Fact]
    public void The_migration_that_adds_the_address_columns_is_named_push_address() =>
        Assert.Contains(LedgerDatabase.Migrations, static m => m.Version == 39 && string.Equals(m.Name, "push_address", StringComparison.Ordinal));

    [Fact]
    public async Task A_new_address_replaces_the_old_one_and_a_delete_or_a_revoke_empties_all_three_columns()
    {
        var cancel = TestContext.Current.CancellationToken;
        var store = Create();
        _ = await store.Mint("code-1", RemoteSecrets.CodeLife, "human:cli", cancel);
        var phone = (await store.Pair("code-1", "token-1", "phone", cancel)).Value.Device!.Id;

        _ = await store.SetPushAddress(phone, "a1b2", "sandbox", categories: null, cancel);
        Advance(TimeSpan.FromMinutes(1));
        var second = PairedDeviceSql.Stamp(_clock.GetUtcNow());
        _ = await store.SetPushAddress(phone, "c3d4", "production", categories: null, cancel);
        var replaced = Columns();
        _ = await store.ForgetPushAddress(phone, cancel);
        var deleted = Columns();
        _ = await store.SetPushAddress(phone, "e5f6", "sandbox", new Core.PhonePush.PushCategoryChanges(NeedsYou: false, PrReady: false, MateUpdate: false), cancel);
        _ = await store.Revoke(phone, "human:cli", cancel);

        Assert.Equal("c3d4|production|" + second, replaced);
        Assert.Equal("||", deleted);
        Assert.Equal("||", Columns());
        using var connection = new SqliteConnection("Data Source=" + Path.Combine(_home.Path, "ledger.db") + ";Pooling=False");
        connection.Open();
        using var flags = connection.CreateCommand();
        flags.CommandText = "SELECT push_needs_you + push_pr_ready + push_mate_update FROM paired_devices";
        Assert.Equal(3L, flags.ExecuteScalar());
    }

    private string Columns()
    {
        using var connection = new SqliteConnection("Data Source=" + Path.Combine(_home.Path, "ledger.db") + ";Pooling=False");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT COALESCE(push_token, '') || '|' || COALESCE(push_environment, '') || '|' || COALESCE(push_given_at, '') FROM paired_devices";
        return (string)command.ExecuteScalar()!;
    }

    [Fact]
    public async Task The_ledger_file_holds_the_hashes_and_never_the_code_or_the_credential()
    {
        var cancel = TestContext.Current.CancellationToken;
        var entropy = new SequentialRemoteEntropy();
        var code = RemoteSecrets.NormalizeCode(RemoteSecrets.NewCode(entropy)) ?? throw new InvalidOperationException("a fresh code normalizes");
        var credential = RemoteSecrets.NewToken(entropy);
        var store = Create();
        _ = await store.Mint(RemoteSecrets.Hash(code), RemoteSecrets.CodeLife, "human:cli", cancel);
        Assert.NotNull((await store.Pair(RemoteSecrets.Hash(code), RemoteSecrets.Hash(credential), "phone", cancel)).Value.Device);
        _database.Dispose();

        var bytes = new List<byte>();
        foreach (var file in Directory.EnumerateFiles(_home.Path, "ledger.db*", SearchOption.AllDirectories))
        {
            bytes.AddRange(await File.ReadAllBytesAsync(file, cancel));
        }

        var text = System.Text.Encoding.Latin1.GetString([.. bytes]);
        Assert.Contains(RemoteSecrets.Hash(credential), text, StringComparison.Ordinal);
        Assert.DoesNotContain(credential, text, StringComparison.Ordinal);
        Assert.DoesNotContain(code, text, StringComparison.Ordinal);
    }
}
