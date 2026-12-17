using System.Diagnostics;
using Aw.Context.Core.Linear;
using Aw.Kernel;

namespace Aw.Context.Infrastructure.Linear;

/// <summary>
/// The <see cref="ILinearProjectUpdates"/> over the Linear source factory (issue 5041): one 'ProjectUpdates' read per fetch, limited to the projects the profile's teams can see, the way the
/// projects feed limits its projects. The read is bounded: the latest <see cref="MaxUpdates"/> updates, so a first run never pulls the workspace's whole history; an update the store has already
/// is written again as it is.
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

    // why: the table needs every field; an update without a usable id, project, author or health is left out (Linear sends all four, so this happens only with a deleted author)
    private static LinearProjectUpdateRow? Row(LinearProjectUpdate update) =>
        LinearExternalIds.Of(update.Id) is { } id && LinearExternalIds.Of(update.Project) is { } project && LinearExternalIds.Of(update.User) is { } author && update.Health is { Length: > 0 } health
            ? new LinearProjectUpdateRow(id, project, health, update.Body, author, update.CreatedAt)
            : null;
}
