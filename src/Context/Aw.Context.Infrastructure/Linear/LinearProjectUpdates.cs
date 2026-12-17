using System.Diagnostics;
using Aw.Context.Core.Linear;
using Aw.Kernel;

namespace Aw.Context.Infrastructure.Linear;

/// <summary>
/// The <see cref="ILinearProjectUpdates"/> over the Linear source factory (issue 5041): one 'ProjectUpdates' read per fetch, limited to the projects the profile's teams can see, the way the
/// projects feed limits its projects. The read is bounded: it asks Linear for <c language="text">orderBy: updatedAt</c> and stops after <see cref="MaxUpdates"/> updates, so a first run never pulls the workspace's whole history;
/// which updates those are is Linear's order (the code does not sort them, and no test checks it against the real Linear). An update the store has already is written again as it is.
/// Limits, all of them by design for now: the store only adds and rewrites rows, so an update that Linear deleted stays in it, and an update past the newest <see cref="MaxUpdates"/> of the whole
/// workspace (not per project) is never read, so a quiet project can show none.
/// </summary>
/// <param name="linear">The factory of Linear's parts.</param>
internal sealed class LinearProjectUpdates(LinearSources linear) : ILinearProjectUpdates
{
    /// <summary>How many updates one fetch reads at most, newest first.</summary>
    public const int MaxUpdates = 100;

    /// <inheritdoc />
    public async ValueTask<Result<IReadOnlyList<LinearProjectUpdateRow>>> Fetch(LinearSettings settings, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var client = linear.CreateClient(settings);
        var filter = settings.Teams.Count > 0 ? LinearFilters.InProjectsOfTeams([], settings.Teams) : null;
        var deadline = linear.Deadline();
        var started = Stopwatch.GetTimestamp();
        var list = new LinearList<LinearUpdatesData, LinearProjectUpdate>("ProjectUpdates", filter, MaxUpdates, static d => d.ProjectUpdates);
        var nodes = await client.Pages(list, () => deadline - Stopwatch.GetElapsedTime(started), cancellationToken).ConfigureAwait(false);
        return nodes.IsError ? nodes.Error : Results.Success<IReadOnlyList<LinearProjectUpdateRow>>([.. nodes.Value.Select(Row).OfType<LinearProjectUpdateRow>()]);
    }

    // why: the table needs every field, so an update without a usable id, project, author or health is left out of the rows (no log, no count); this is a defensive check, the code does not know when Linear would send such an update
    private static LinearProjectUpdateRow? Row(LinearProjectUpdate update) =>
        LinearExternalIds.Of(update.Id) is { } id && LinearExternalIds.Of(update.Project) is { } project && LinearExternalIds.Of(update.User) is { } author && update.Health is { Length: > 0 } health
            ? new LinearProjectUpdateRow(id, project, health, update.Body, author, update.CreatedAt)
            : null;
}
