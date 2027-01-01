using System.Globalization;
using Aw.Kernel;
using Aw.Kernel.Data;
using Aw.Kernel.Ids;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Remote;
using Aw.Sindri.Infrastructure.Ledger;
using Microsoft.Data.Sqlite;

namespace Aw.Sindri.Infrastructure.Remote;

/// <summary>
/// The 'pair_codes', 'paired_devices' and 'remote_state' tables of the ledger file (migration 33, boards PR 13). A ledger older than 33 has no devices and no choice yet, so remote access reads as on.
/// It stores hashes only; the code and the token never reach it.
/// </summary>
/// <param name="database">The ledger file.</param>
/// <param name="ids">Makes device and code row ids.</param>
/// <param name="clock">Stamps the rows and decides expiry.</param>
internal sealed partial class SqlitePairedDeviceStore(LedgerDatabase database, IIdGenerator ids, TimeProvider clock) : IPairedDeviceStore
{
    private static readonly TimeSpan _keepCodes = TimeSpan.FromDays(1);

    public async ValueTask<Result<RemoteState>> State(CancellationToken cancellationToken)
    {
        var rows = await Read(new SqlStatement("SELECT enabled, changed_at, changed_by FROM remote_state WHERE id = 1"), PairedDeviceSql.StateMapper.Instance, cancellationToken).ConfigureAwait(false);
        return rows.IsError ? rows.Error : rows.Value.Count == 0 ? RemoteState.Default : rows.Value[0];
    }

    public async ValueTask<Result<string>> InstallKey(CancellationToken cancellationToken)
    {
        var writable = await database.Writable(cancellationToken).ConfigureAwait(false);   // why: the migration makes the id, so a home with no ledger yet gets one here
        if (writable.IsError)
        {
            return writable.Error;
        }

        var rows = await Read(new SqlStatement("SELECT install_id FROM remote_install WHERE id = 1"), PairedDeviceSql.TextMapper.Instance, cancellationToken).ConfigureAwait(false);
        return rows.IsError ? rows.Error : rows.Value.Count == 0 ? SindriErrors.RemoteOff.With("the ledger has no install id (fix: sindri doctor)") : rows.Value[0];
    }

    public async ValueTask<Result<RemoteState>> SetEnabled(bool enabled, string actor, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(actor);
        var begun = await Begin(cancellationToken).ConfigureAwait(false);
        if (begun.IsError)
        {
            return begun.Error;
        }

        await using (begun.Value.ConfigureAwait(false))
        {
            var now = clock.GetUtcNow();
            if (!enabled)
            {
                var cleared = await SqliteQueries.Execute(begun.Value, new SqlStatement(PairedDeviceSql.ClearAllPush), cancellationToken).ConfigureAwait(false);
                if (cleared.IsError)
                {
                    return LedgerDatabase.Translate(cleared.Error);
                }

                var burned = await BurnCodes(begun.Value, now, cancellationToken).ConfigureAwait(false);
                if (burned.IsError)
                {
                    return burned.Error;
                }
            }

            var write = new SqlStatement(PairedDeviceSql.SetState, c => c.Bind("$enabled", enabled ? 1 : 0).Bind("$now", PairedDeviceSql.Stamp(now)).Bind("$by", actor), "remote_state");
            var written = await LeaseReads.WriteAndCommit(begun.Value, write, cancellationToken).ConfigureAwait(false);
            return written.IsError ? written.Error : new RemoteState(enabled, now, actor);
        }
    }

    public async ValueTask<Result<PairCodeMinted>> Mint(string codeHash, TimeSpan life, string mintedBy, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(codeHash);
        ArgumentException.ThrowIfNullOrWhiteSpace(mintedBy);
        var begun = await Begin(cancellationToken).ConfigureAwait(false);
        if (begun.IsError)
        {
            return begun.Error;
        }

        await using (begun.Value.ConfigureAwait(false))
        {
            var now = clock.GetUtcNow();
            var expires = now + life;
            var stamp = PairedDeviceSql.Stamp(now);
            SqlStatement[] writes =
            [
                new(PairedDeviceSql.RetireOlder, c => c.Bind("$now", stamp), "pair_codes"),
                new(PairedDeviceSql.DropOld, c => c.Bind("$before", PairedDeviceSql.Stamp(now - _keepCodes)), "pair_codes"),
                new(PairedDeviceSql.InsertCode, c => c.Bind("$id", "pc_" + ids.NewId().ToString("N", CultureInfo.InvariantCulture)).Bind("$hash", codeHash).Bind("$now", stamp).Bind("$expires", PairedDeviceSql.Stamp(expires)).Bind("$by", mintedBy), "pair_codes"),
            ];
            foreach (var write in writes)
            {
                var written = await SqliteQueries.Execute(begun.Value, write, cancellationToken).ConfigureAwait(false);
                if (written.IsError)
                {
                    return LedgerDatabase.Translate(written.Error);
                }
            }

            var committed = await begun.Value.Commit(cancellationToken).ConfigureAwait(false);
            return committed.IsError ? LedgerDatabase.Translate(committed.Error) : new PairCodeMinted(expires);
        }
    }

    public async ValueTask<Result<PairAttempt>> Pair(string codeHash, string tokenHash, string name, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(codeHash);
        ArgumentException.ThrowIfNullOrWhiteSpace(tokenHash);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        var begun = await Begin(cancellationToken).ConfigureAwait(false);
        if (begun.IsError)
        {
            return begun.Error;
        }

        await using (begun.Value.ConfigureAwait(false))
        {
            var now = clock.GetUtcNow();
            var stamp = PairedDeviceSql.Stamp(now);
            var device = DeviceId.New(ids);
            var consumed = await SqliteQueries.Execute(begun.Value, new SqlStatement(PairedDeviceSql.Consume, c => c.Bind("$now", stamp).Bind("$device", device.Value).Bind("$hash", codeHash), "pair_codes"), cancellationToken).ConfigureAwait(false);
            if (consumed.IsError)
            {
                return LedgerDatabase.Translate(consumed.Error);
            }

            return consumed.Value == 1
                ? await Insert(begun.Value, new PairedDevice(device, name, now, LastSeenAt: null, RevokedAt: null, RevokedBy: null), codeHash, tokenHash, cancellationToken).ConfigureAwait(false)
                : new PairAttempt(Device: null);   // why: a wrong code writes nothing; the session rolls back when it is disposed
        }
    }

    public async ValueTask<Result<bool>> Pairs(string codeHash, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(codeHash);
        var read = new SqlStatement(PairedDeviceSql.SelectLiveCode, c => c.Bind("$hash", codeHash).Bind("$now", PairedDeviceSql.Stamp(clock.GetUtcNow())));
        var rows = await Read(read, PairedDeviceSql.TextMapper.Instance, cancellationToken).ConfigureAwait(false);
        return rows.IsError ? rows.Error : rows.Value.Count > 0;
    }

    public async ValueTask<Result<IReadOnlyList<PairedDevice>>> Devices(CancellationToken cancellationToken) =>
        await ReadDevices(" ORDER BY paired_at DESC, id DESC", bind: null, cancellationToken).ConfigureAwait(false);

    public async ValueTask<Result<PairedDevice?>> FindByToken(string tokenHash, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tokenHash);
        var rows = await ReadDevices(" WHERE token_hash = $hash", c => c.Bind("$hash", tokenHash), cancellationToken).ConfigureAwait(false);
        return rows.IsError ? rows.Error : Results.Success(rows.Value.Count == 0 ? null : rows.Value[0]);
    }

    public async ValueTask<Result<bool>> IsLive(DeviceId id, CancellationToken cancellationToken)
    {
        var rows = await ReadDevices(" WHERE id = $id", c => c.Bind("$id", id.Value), cancellationToken).ConfigureAwait(false);
        return rows.IsError ? rows.Error : rows.Value.Count == 1 && rows.Value[0].LiveAt(clock.GetUtcNow());
    }

    public async ValueTask<Result<PairedDevice>> Revoke(DeviceId id, string actor, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(actor);
        var begun = await Begin(cancellationToken).ConfigureAwait(false);
        if (begun.IsError)
        {
            return begun.Error;
        }

        await using (begun.Value.ConfigureAwait(false))
        {
            var found = await SqliteQueries.List(begun.Value, ById(id), PairedDeviceSql.DeviceMapper.Instance, cancellationToken).ConfigureAwait(false);
            if (found.IsError)
            {
                return LedgerDatabase.Translate(found.Error);
            }

            if (found.Value.Count == 0)
            {
                return SindriErrors.RemoteDeviceNotFound.With(id.Value);
            }

            var now = clock.GetUtcNow();
            var burned = await BurnCodes(begun.Value, now, cancellationToken).ConfigureAwait(false);
            if (burned.IsError)
            {
                return burned.Error;
            }

            if (found.Value[0].RevokedAt is not null)
            {
                // why: revoked already; the first revoke's time and actor stand, and only the burn is committed
                var committed = await begun.Value.Commit(cancellationToken).ConfigureAwait(false);
                return committed.IsError ? LedgerDatabase.Translate(committed.Error) : found.Value[0];
            }

            var write = new SqlStatement(PairedDeviceSql.Revoke,
                c => c.Bind("$now", PairedDeviceSql.Stamp(now)).Bind("$by", actor).Bind("$id", id.Value), $"paired device {id.Value}");
            var written = await LeaseReads.WriteAndCommit(begun.Value, write, cancellationToken).ConfigureAwait(false);
            return written.IsError ? written.Error : found.Value[0] with { RevokedAt = now, RevokedBy = actor, Notifications = false };
        }
    }

    public async ValueTask<Result<Unit>> Touch(DeviceId id, CancellationToken cancellationToken)
    {
        var begun = await Begin(cancellationToken).ConfigureAwait(false);
        if (begun.IsError)
        {
            return begun.Error;
        }

        await using (begun.Value.ConfigureAwait(false))
        {
            // why: the revoke and the 30-day test sit in the statement, so a touch that lost a race with a revoke, or came after the pairing ran out, changes nothing
            var now = clock.GetUtcNow();
            var write = new SqlStatement("UPDATE paired_devices SET last_seen_at = $now WHERE id = $id AND revoked_at IS NULL AND COALESCE(last_seen_at, paired_at) > $cutoff",
                c => c.Bind("$now", PairedDeviceSql.Stamp(now)).Bind("$id", id.Value).Bind("$cutoff", PairedDeviceSql.Stamp(now - RemoteSecrets.DeviceIdle)), $"paired device {id.Value}");
            return await LeaseReads.WriteAndCommit(begun.Value, write, cancellationToken).ConfigureAwait(false);
        }
    }

    private async ValueTask<Result<IReadOnlyList<PairedDevice>>> ReadDevices(string tail, Action<SqliteCommand>? bind, CancellationToken cancellationToken)
    {
        var schema = await database.Schema(cancellationToken).ConfigureAwait(false);
        if (schema.IsError)
        {
            return schema.Error;
        }

        var select = schema.Value.Applied < LedgerDatabase.PushAddressVersion ? PairedDeviceSql.SelectDeviceWithoutPush : PairedDeviceSql.SelectDevice;
        return await Read(new SqlStatement(select + tail, bind), PairedDeviceSql.DeviceMapper.Instance, cancellationToken).ConfigureAwait(false);
    }

    // why: a code made before an off or a revoke must not pair a device after it
    private static async ValueTask<Result<Unit>> BurnCodes(SqliteUnitOfWork session, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var burn = new SqlStatement(PairedDeviceSql.RetireOlder, c => c.Bind("$now", PairedDeviceSql.Stamp(now)), "pair_codes");
        var burned = await SqliteQueries.Execute(session, burn, cancellationToken).ConfigureAwait(false);
        return burned.IsError ? LedgerDatabase.Translate(burned.Error) : Unit.Value;
    }

    private static SqlStatement ById(DeviceId id) => new(PairedDeviceSql.SelectDevice + " WHERE id = $id", c => c.Bind("$id", id.Value));

    // why: read after Consume in the same transaction, so the minter named on the row is the one whose code paired this device
    private static async ValueTask<Result<PairAttempt>> Insert(SqliteUnitOfWork session, PairedDevice unnamed, string codeHash, string tokenHash, CancellationToken cancellationToken)
    {
        var minter = await SqliteQueries.List(session, new SqlStatement(PairedDeviceSql.SelectMinter, c => c.Bind("$hash", codeHash)), PairedDeviceSql.TextMapper.Instance, cancellationToken).ConfigureAwait(false);
        if (minter.IsError)
        {
            return LedgerDatabase.Translate(minter.Error);
        }

        var device = unnamed with { PairedBy = minter.Value[0] };
        var insert = new SqlStatement(PairedDeviceSql.InsertDevice,
            c => c.Bind("$id", device.Id.Value).Bind("$name", device.Name).Bind("$hash", tokenHash).Bind("$now", PairedDeviceSql.Stamp(device.PairedAt)).Bind("$by", device.PairedBy), $"paired device {device.Id.Value}");
        var written = await LeaseReads.WriteAndCommit(session, insert, cancellationToken).ConfigureAwait(false);
        return written.IsError ? written.Error : new PairAttempt(device);
    }

    private ValueTask<Result<SqliteUnitOfWork>> Begin(CancellationToken cancellationToken) => database.BeginWrite(cancellationToken);

    private async ValueTask<Result<IReadOnlyList<T>>> Read<T>(SqlStatement statement, IRowMapper<T> mapper, CancellationToken cancellationToken)
    {
        var schema = await database.Schema(cancellationToken).ConfigureAwait(false);
        if (schema.IsError || schema.Value.Applied < LedgerDatabase.PairedDevicesVersion)
        {
            return schema.IsError ? schema.Error : Results.Success<IReadOnlyList<T>>([]);
        }

        var read = await database.Sessions.BeginRead(cancellationToken).ConfigureAwait(false);
        if (read.IsError)
        {
            return LedgerDatabase.Translate(read.Error);
        }

        await using (read.Value.ConfigureAwait(false))
        {
            var rows = await SqliteQueries.List(read.Value, statement, mapper, cancellationToken).ConfigureAwait(false);
            return rows.IsError ? LedgerDatabase.Translate(rows.Error) : rows;
        }
    }
}
