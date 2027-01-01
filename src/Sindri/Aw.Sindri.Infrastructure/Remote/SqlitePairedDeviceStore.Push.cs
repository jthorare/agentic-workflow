using Aw.Kernel;
using Aw.Kernel.Data;
using Aw.Sindri.Core.PhonePush;
using Aw.Sindri.Core.Remote;
using Aw.Sindri.Infrastructure.Ledger;

namespace Aw.Sindri.Infrastructure.Remote;

/// <summary>The address Apple reaches a device at (the columns of 'paired_devices' its own migration added). A revoke empties them in the store's other part.</summary>
internal sealed partial class SqlitePairedDeviceStore
{
    public ValueTask<Result<bool>> SetPushAddress(DeviceId id, string token, string environment, PushCategoryChanges? categories,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(token);
        ArgumentException.ThrowIfNullOrWhiteSpace(environment);
        return WritePush(id, token, environment, categories, cancellationToken);
    }

    public ValueTask<Result<bool>> ForgetPushAddress(DeviceId id,
        CancellationToken cancellationToken) => WritePush(id, token: null, environment: null, categories: null, cancellationToken);

    public async ValueTask<Result<IReadOnlyList<(PairedDevice Device, PushAddress Address)>>> PushTargets(CancellationToken cancellationToken)
    {
        var schema = await database.Schema(cancellationToken).ConfigureAwait(false);
        if (schema.IsError || schema.Value.Applied < LedgerDatabase.PushAddressVersion)
        {
            return schema.IsError ? schema.Error : Results.Success<IReadOnlyList<(PairedDevice Device, PushAddress Address)>>([]);
        }

        return await Read(new SqlStatement(PairedDeviceSql.SelectPushTargets), PairedDeviceSql.TargetMapper.Instance, cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask<Result<Unit>> ForgetGonePushAddress(string token, DateTimeOffset? goneSince, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(token);
        var begun = await Begin(cancellationToken).ConfigureAwait(false);
        if (begun.IsError)
        {
            return begun.Error;
        }

        await using (begun.Value.ConfigureAwait(false))
        {
            var since = goneSince is { } at ? PairedDeviceSql.Stamp(at) : null;
            var write = new SqlStatement(PairedDeviceSql.ForgetGonePush, c => c.Bind("$token", token).Bind("$since", since), "paired_devices");
            return await LeaseReads.WriteAndCommit(begun.Value, write, cancellationToken).ConfigureAwait(false);
        }
    }

    private static long? Flag(bool? value) => value switch { true => 1, false => 0, null => null };

    private async ValueTask<Result<bool>> WritePush(DeviceId id, string? token, string? environment, PushCategoryChanges? categories,
        CancellationToken cancellationToken)
    {
        var begun = await Begin(cancellationToken).ConfigureAwait(false);
        if (begun.IsError)
        {
            return begun.Error;
        }

        await using (begun.Value.ConfigureAwait(false))
        {
            var write = new SqlStatement(PairedDeviceSql.SetPush, c => c.Bind("$token", token).Bind("$environment", environment)
                .Bind("$needs", Flag(categories?.NeedsYou)).Bind("$pr", Flag(categories?.PrReady)).Bind("$mate", Flag(categories?.MateUpdate))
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
