using Aw.Kernel;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Messages;

namespace Aw.Sindri.Features.MessageRowState;

/// <summary>A stub until M1h's green: plain snooze on a Messages row, its wake at the time and its early return (messages spec §9.4).</summary>
/// <param name="writes">Appends the Home row events.</param>
/// <param name="clock">The clock.</param>
internal sealed class SnoozeMessageRow(HomeRowWrites writes, TimeProvider clock)
{
    public ValueTask<Result<long>> Snooze(HomeRowId row, DateTimeOffset until, CancellationToken cancellationToken)
    {
        _ = (writes, clock, row, until, cancellationToken);
        throw new NotSupportedException("SnoozeMessageRow is not built yet: messages spec §14 phase M1h");
    }

    public ValueTask<Result<bool>> Wake(HomeRowId row, MessageAddress? address, CancellationToken cancellationToken)
    {
        _ = (row, address, cancellationToken);
        throw new NotSupportedException("SnoozeMessageRow.Wake is not built yet: messages spec §14 phase M1h");
    }
}
