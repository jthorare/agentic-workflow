using Aw.Kernel;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Core.NeedsYou;

internal sealed partial class NeedsYouProjection
{
    /// <summary>A lost agent that reports again has a row until it is brought back or goes silent (issue 6385).</summary>
    private async ValueTask<Result<Unit>> AgentBack(LedgerEvent recorded, IViewRows rows, CancellationToken cancellationToken)
    {
        if (string.Equals(recorded.Envelope.Type, EventTypes.LaunchRevived, StringComparison.Ordinal))
        {
            var revived = events.Payload<LaunchRevived>(recorded);
            return revived.IsError ? revived.Error : await rows.Delete(ViewNames.NeedsYou, NeedsYouRowIds.AgentBack(revived.Value.Launch).Value, cancellationToken).ConfigureAwait(false);
        }

        var back = events.Payload<LaunchReturned>(recorded);
        if (back.IsError)
        {
            return back.Error;
        }

        if (!back.Value.Running)
        {
            return await rows.Delete(ViewNames.NeedsYou, NeedsYouRowIds.AgentBack(back.Value.Launch).Value, cancellationToken).ConfigureAwait(false);
        }

        var item = await rows.Get<ItemRow>(ViewNames.Items, back.Value.Item.Value, cancellationToken).ConfigureAwait(false);
        return item.IsError
            ? item.Error
            : await Put(rows, NeedsYouRows.ForAgentBack(back.Value, recorded.Envelope.OccurredAt, item.Value?.Repo), recorded, cancellationToken).ConfigureAwait(false);
    }
}
