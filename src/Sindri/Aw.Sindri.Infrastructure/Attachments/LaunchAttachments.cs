using Aw.Sindri.Core.Attachments;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Infrastructure.Attachments;

/// <summary>The attachment folder a launch's sandbox reads: its run's card, else the launch's own. An upload for the same session resolves to the same folder.</summary>
internal static class LaunchAttachments
{
    internal static async ValueTask<string?> Folder(IAttachmentStore? store, IWorkflowRunStore? runs, LaunchRequest launch, CancellationToken cancellationToken)
    {
        if (store is null)
        {
            return null;
        }

        var card = launch.Node is { } node && runs is not null && await runs.Get(node.Run, cancellationToken).ConfigureAwait(false) is { IsSuccess: true } run
            ? CardBoundRun.CardOf(run.Value.Trigger)
            : null;
        // why: a folder that can't be made leaves the launch with no attachments; it never stops the launch
        return store.Folder(AttachmentFolder.OfLaunch(launch.Launch, card)) is { IsSuccess: true } folder ? folder.Value : null;
    }
}
