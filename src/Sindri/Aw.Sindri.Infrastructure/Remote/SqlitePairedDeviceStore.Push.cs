using Aw.Kernel;
using Aw.Kernel.Data;
using Aw.Sindri.Core.Remote;
using Aw.Sindri.Infrastructure.Ledger;

namespace Aw.Sindri.Infrastructure.Remote;

/// <summary>The address Apple reaches a device at (the two columns of 'paired_devices' its own migration added). A revoke empties them in the store's other part.</summary>
internal sealed partial class SqlitePairedDeviceStore
{
    public ValueTask<Result<bool>> SetPushAddress(DeviceId id, string token, string environment, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(token);
        ArgumentException.ThrowIfNullOrWhiteSpace(environment);
        return WritePush(id, token, environment, cancellationToken);
    }

    public ValueTask<Result<bool>> ForgetPushAddress(DeviceId id, CancellationToken cancellationToken) => WritePush(id, token: null, environment: null, cancellationToken);

    private async ValueTask<Result<bool>> WritePush(DeviceId id, string? token, string? environment, CancellationToken cancellationToken)
    {
        var begun = await Begin(cancellationToken).ConfigureAwait(false);
        if (begun.IsError)
        {
            return begun.Error;
        }

        await using (begun.Value.ConfigureAwait(false))
        {
            var write = new SqlStatement(PairedDeviceSql.SetPush, c => c.Bind("$token", token).Bind("$environment", environment)
                .Bind("$at", token is null ? null : PairedDeviceSql.Stamp(clock.GetUtcNow())).Bind("$id", id.Value), $"paired device {id.Value}");
            var written = await SqliteQueries.Execute(begun.Value, write, cancellationToken).ConfigureAwait(false);
            if (written.IsError)
            {
                return LedgerDatabase.Translate(written.Error);
            }

            var committed = await begun.Value.Commit(cancellationToken).ConfigureAwait(false);
            return committed.IsError ? LedgerDatabase.Translate(committed.Error) : written.Value == 1;
        }
    }
}
