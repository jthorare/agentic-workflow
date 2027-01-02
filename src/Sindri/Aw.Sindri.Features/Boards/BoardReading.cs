using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>One board as a read serves it: composed with its open PRs, then the open decisions, the workflow runs and each card's status. The board read and the card read share it, so they can't disagree.</summary>
/// <param name="views">The views.</param>
/// <param name="composer">Composes the cards with the open PRs.</param>
/// <param name="statuses">Says each card's status.</param>
/// <param name="launchFiles">The launch marker files for live skill waiting state, when wired.</param>
/// <param name="runProgress">Loads live workflow step progress and launch heartbeats, when wired.</param>
/// <param name="subtasks">Counts each card's subtasks, when wired.</param>
[AwService(AwServiceLifetime.Scoped)]
internal sealed class BoardReading(IBoardViewReader views, OpenPrBoardComposer composer, CardStatuses statuses,
    ILaunchSignals? launchFiles = null, CardRunProgressReader? runProgress = null, CardSubtasks? subtasks = null)
{
    /// <summary>The board with that id, or null when the views hold none.</summary>
    public async ValueTask<Result<ComposedBoard?>> Read(BoardId board, CallerContext caller, CancellationToken cancellationToken) =>
        await Join(await composer.Compose(board, cancellationToken).ConfigureAwait(false), caller, cancellationToken).ConfigureAwait(false);

    /// <summary>One card of its board, with everything the board read joins to it.</summary>
    public async ValueTask<Result<ComposedBoard?>> Read(BoardId board, BoardCardId card, CallerContext caller, CancellationToken cancellationToken) =>
        await Join(await composer.Compose(board, card, cancellationToken).ConfigureAwait(false), caller, cancellationToken).ConfigureAwait(false);

    /// <summary>A board from its row: a default board made a moment ago that the views don't hold yet.</summary>
    public async ValueTask<Result<ComposedBoard?>> Read(BoardRow board, CallerContext caller, CancellationToken cancellationToken) =>
        await Join(await composer.Compose(board, cancellationToken).ConfigureAwait(false), caller, cancellationToken).ConfigureAwait(false);

    private async ValueTask<Result<ComposedBoard?>> Join(Result<ComposedBoard?> composed, CallerContext caller, CancellationToken cancellationToken)
    {
        if (composed.IsError || composed.Value is null)
        {
            return composed;
        }

        var joined = await CardDecisions.Join(composed.Value, views, caller, cancellationToken).ConfigureAwait(false);
        if (joined.IsError)
        {
            return joined.Error;
        }

        var withRuns = await CardRuns.Join(joined.Value, views, launchFiles, new CardRunSources(runProgress, composer.LatestScan()), cancellationToken).ConfigureAwait(false);
        if (withRuns.IsError)
        {
            return withRuns.Error;
        }

        var counted = subtasks is null ? withRuns.Value : await subtasks.Join(withRuns.Value, cancellationToken).ConfigureAwait(false);
        return statuses.Fill(counted, launchFiles);
    }
}
