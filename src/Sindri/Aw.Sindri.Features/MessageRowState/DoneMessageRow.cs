using Aw.Kernel;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Messages;

namespace Aw.Sindri.Features.MessageRowState;

/// <summary>A stub until M1h's green: Done on a Messages row and its return (messages spec §7.2 "Done and return", W9).</summary>
/// <param name="writes">Appends the Home row events.</param>
internal sealed class DoneMessageRow(HomeRowWrites writes)
{
    public ValueTask<Result<long>> Done(HomeRowId row, CancellationToken cancellationToken)
    {
        _ = (writes, row, cancellationToken);
        throw new NotSupportedException("DoneMessageRow is not built yet: messages spec §14 phase M1h");
    }

    public ValueTask<Result<bool>> Revive(HomeRowId row, MessageAddress address, CancellationToken cancellationToken)
    {
        _ = (row, address, cancellationToken);
        throw new NotSupportedException("DoneMessageRow.Revive is not built yet: messages spec §14 phase M1h");
    }
}
