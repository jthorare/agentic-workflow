using Aw.Sindri.Core.Home;
using Aw.Sindri.Core.Messages;

namespace Aw.Sindri.Features.MessageRowState;

/// <summary>A stub until M1h's green: marks list rows Done or snoozed from Home's view (W9).</summary>
/// <param name="view">Home's rows.</param>
internal sealed class MessageRowStates(IHomeViewReader view)
{
    public ValueTask<IReadOnlyList<ThreadRow>> Mark(IReadOnlyList<ThreadRow> rows, CancellationToken cancellationToken)
    {
        _ = (view, rows, cancellationToken);
        throw new NotSupportedException("MessageRowStates is not built yet: messages spec §14 phase M1h");
    }
}
