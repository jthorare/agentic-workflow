using Aw.Kernel.Testing;
using Aw.Sindri.Core.Remote;
using Aw.Sindri.Infrastructure;
using Aw.Sindri.Infrastructure.Ledger;
using Aw.Sindri.Infrastructure.Remote;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.Ledger;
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
    public void The_migration_that_makes_the_tables_is_number_32_and_named_paired_devices() =>
        Assert.Contains(LedgerDatabase.Migrations, static m => m.Version == 32 && string.Equals(m.Name, "paired_devices", StringComparison.Ordinal));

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
