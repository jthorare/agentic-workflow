using Aw.Kernel;
using Aw.Kernel.Ids;
using Aw.Sindri.Core.Remote;
using Aw.Sindri.Infrastructure.Ledger;

namespace Aw.Sindri.Infrastructure.Remote;

/// <summary>Pair codes, paired devices and the remote state in the ledger file (migration 28). A stub until the red tests are in: every call throws.</summary>
/// <param name="database">The ledger file.</param>
/// <param name="ids">The id port.</param>
/// <param name="clock">The clock.</param>
internal sealed class SqlitePairedDeviceStore(LedgerDatabase database, IIdGenerator ids, TimeProvider clock) : IPairedDeviceStore
{
    private readonly (LedgerDatabase Database, IIdGenerator Ids, TimeProvider Clock) _ports = (database, ids, clock);

    public ValueTask<Result<string>> InstallKey(CancellationToken cancellationToken) => throw Missing();

    public ValueTask<Result<RemoteState>> State(CancellationToken cancellationToken) => throw Missing();

    public ValueTask<Result<RemoteState>> SetEnabled(bool enabled, string actor, CancellationToken cancellationToken) => throw Missing();

    public ValueTask<Result<PairCodeMinted>> Mint(string codeHash, TimeSpan life, CancellationToken cancellationToken) => throw Missing();

    public ValueTask<Result<PairAttempt>> Pair(string codeHash, string tokenHash, string name, CancellationToken cancellationToken) => throw Missing();

    public ValueTask<Result<IReadOnlyList<PairedDevice>>> Devices(CancellationToken cancellationToken) => throw Missing();

    public ValueTask<Result<PairedDevice?>> FindByToken(string tokenHash, CancellationToken cancellationToken) => throw Missing();

    public ValueTask<Result<bool>> IsLive(DeviceId id, CancellationToken cancellationToken) => throw Missing();

    public ValueTask<Result<PairedDevice>> Revoke(DeviceId id, string actor, CancellationToken cancellationToken) => throw Missing();

    public ValueTask<Result<Unit>> Touch(DeviceId id, CancellationToken cancellationToken) => throw Missing();

    private NotSupportedException Missing() => new($"the paired device store isn't written yet ({_ports.Database.GetType().Name})");
}
