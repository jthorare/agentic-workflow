using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Scheduling;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// The 'board-linear-sync' scheduled service (issue 5524): every two minutes, syncs every board linked to a Linear project from Context's stored Linear issues.
/// Quiet when no project-backed board exists or when nothing changed.
/// </summary>
internal sealed class BoardLinearSyncService(IBoardViewReader views, BoardLinearProjectSync sync, ICallerContextAccessor callers) : IScheduledService
{
    /// <summary>What the service does, as GET /sindri/services says it.</summary>
    public const string Description = "Syncs Linear issues onto project and Assigned to me boards.";

    internal static ServiceName ServiceId { get; } = ServiceName.From("board-linear-sync");

    /// <summary>Runs without a profile entry, every two minutes.</summary>
    internal static BuiltInService BuiltIn { get; } = new(ServiceId, new Cadence(TimeSpan.FromMinutes(2)), Description);

    public ServiceName Identity() => ServiceId;

    public async ValueTask<Result<ScheduledResult>> Run(ScheduledRun run, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(run);
        var boards = await views.List<BoardRow>(ViewNames.Boards, cancellationToken).ConfigureAwait(false);
        if (boards.IsError)
        {
            return boards.Error;
        }

        var linked = boards.Value.Where(static b => !b.Archived && (b.Assignee is not null || !string.IsNullOrWhiteSpace(b.ProjectKey))).ToList();
        if (linked.Count == 0)
        {
            return ScheduledResult.Quiet;
        }

        using var entered = callers.Current is null ? callers.EnterService(ServiceId.Value) : null;
        return await SyncAll(linked, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<ScheduledResult>> SyncAll(List<BoardRow> linked, CancellationToken cancellationToken)
    {
        Error? firstError = null;
        var added = 0;
        var updated = 0;
        var synced = 0;
        foreach (var board in linked)
        {
            var result = await sync.SyncBoard(board, cancellationToken).ConfigureAwait(false);
            if (result.IsError)
            {
                firstError ??= result.Error;
                continue;
            }

            synced++;
            added += result.Value.Added;
            updated += result.Value.Updated + result.Value.Removed;
        }

        if (firstError is not null)
        {
            return firstError;
        }

        return added == 0 && updated == 0
            ? ScheduledResult.Quiet
            : new ScheduledResult(Idle: false, string.Create(CultureInfo.InvariantCulture, $"ok: {synced} board(s) synced (+{added}, ~{updated})"));
    }
}
