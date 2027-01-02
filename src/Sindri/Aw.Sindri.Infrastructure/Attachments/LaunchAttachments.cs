using Aw.Sindri.Core.Attachments;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Infrastructure.Attachments;

/// <summary>The attachment folder a launch's sandbox reads: its run's card, else the launch's own. An upload for the same session resolves to the same folder.</summary>
internal static class LaunchAttachments
{
    internal static async ValueTask<string?> Folder(LaunchAttachmentSources sources, LaunchRequest launch, CancellationToken cancellationToken)
    {
        if (sources.Store is not { } store)
        {
            return null;
        }

        var first = await First(sources.Views, launch.Resume, cancellationToken).ConfigureAwait(false);
        var card = AttachmentCard.Of(
            await TriggerOf(sources.Runs, launch.Node?.Run, cancellationToken).ConfigureAwait(false),
            await TriggerOf(sources.Runs, WorkflowRunId.TryFrom(first?.Step?.Run, out var began) ? began : null, cancellationToken).ConfigureAwait(false));
        var held = await Exists(sources.Cards, card, cancellationToken).ConfigureAwait(false) ? card : null;

        // why: a folder that can't be made leaves the launch with no attachments; it never stops the launch
        return store.Folder(AttachmentFolder.OfLaunch(first?.Id ?? launch.Launch, held)) is { IsSuccess: true } folder ? folder.Value : null;
    }

    private static async ValueTask<LaunchRow?> First(IViewReader? views, SessionId? resumed, CancellationToken cancellationToken) =>
        resumed is not null && views is not null && await views.List<LaunchRow>(ViewNames.Launches, cancellationToken).ConfigureAwait(false) is { IsSuccess: true } rows
            ? AttachmentConversation.First(rows.Value, resumed)
            : null;

    private static async ValueTask<bool> Exists(IBoardCards? cards, BoardCardId? card, CancellationToken cancellationToken) =>
        card is { } named && cards is not null && await cards.Get(named, cancellationToken).ConfigureAwait(false) is { IsSuccess: true, Value: not null };

    private static async ValueTask<string?> TriggerOf(IWorkflowRunStore? runs, WorkflowRunId? run, CancellationToken cancellationToken) =>
        runs is not null && run is { } id && await runs.Get(id, cancellationToken).ConfigureAwait(false) is { IsSuccess: true } read ? read.Value.Trigger : null;
}
