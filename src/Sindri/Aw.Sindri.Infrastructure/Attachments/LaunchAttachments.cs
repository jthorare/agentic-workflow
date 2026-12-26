using Aw.Sindri.Core.Attachments;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Infrastructure.Attachments;

/// <summary>The attachment folder a launch's sandbox reads: its run's card, else the launch's own. An upload for the same session resolves to the same folder.</summary>
internal static class LaunchAttachments
{
    internal static async ValueTask<string?> Folder(IAttachmentStore? store, IWorkflowRunStore? runs, IViewReader? views, IBoardCards? cards, LaunchRequest launch, CancellationToken cancellationToken)
    {
        if (store is null)
        {
            return null;
        }

        var launches = launch.Resume is not null && views is not null && await views.List<LaunchRow>(ViewNames.Launches, cancellationToken).ConfigureAwait(false) is { IsSuccess: true } rows
            ? rows.Value
            : [];
        var first = AttachmentConversation.First(launches, launch.Resume);
        var card = await CardOf(runs, launch.Node?.Run, cancellationToken).ConfigureAwait(false)
            ?? await CardOf(runs, WorkflowRunId.TryFrom(first?.Step?.Run, out var began) ? began : null, cancellationToken).ConfigureAwait(false);
        if (card is { } named && (cards is null || await cards.Get(named, cancellationToken).ConfigureAwait(false) is not { IsSuccess: true, Value: not null }))
        {
            card = null;
        }

        // why: a folder that can't be made leaves the launch with no attachments; it never stops the launch
        return store.Folder(AttachmentFolder.OfLaunch(first?.Id ?? launch.Launch, card)) is { IsSuccess: true } folder ? folder.Value : null;
    }

    private static async ValueTask<BoardCardId?> CardOf(IWorkflowRunStore? runs, WorkflowRunId? run, CancellationToken cancellationToken) =>
        runs is not null && run is { } id && await runs.Get(id, cancellationToken).ConfigureAwait(false) is { IsSuccess: true } read ? CardBoundRun.StampedCardOf(read.Value.Trigger) : null;
}
