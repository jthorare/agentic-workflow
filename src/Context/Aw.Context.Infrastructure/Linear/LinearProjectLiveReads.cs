using Aw.Context.Core;
using Aw.Context.Core.Linear;
using Aw.Context.Core.Sources;
using Aw.Kernel;

namespace Aw.Context.Infrastructure.Linear;

/// <summary>
/// The <see cref="ILinearProjectLiveReads"/> over the read client (issue 4980): one request per call with the read key, never the store. 'Entity not found' (SND-CONTEXT-073) is a missing record, so null;
/// every other failure of the client passes through. A project none of whose teams is one of the profile's counts as missing, as an issue outside them does.
/// </summary>
/// <param name="linear">The factory of Linear's parts.</param>
internal sealed class LinearProjectLiveReads(LinearSources linear) : ILinearProjectLiveReads
{
    /// <inheritdoc />
    public async ValueTask<Result<LinearProjectView?>> Project(LinearSettings settings, ExternalId projectId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var data = await Read(settings, "LiveProject", projectId.Value, new LinearLiveProjectData(), cancellationToken).ConfigureAwait(false);
        if (data.IsError)
        {
            return data.Error;
        }

        if (data.Value.Project is not { } project)
        {
            return Results.Success<LinearProjectView?>(value: null);
        }

        return LinearProjectViews.Of(project) is { } view
            ? Results.Success(Listed(settings, view) ? view : null)
            : ContextErrors.LinearUnexpectedReply.With($"Linear answered project {projectId.Value} without a usable id; the live-read query may need updating.");
    }

    /// <inheritdoc />
    public async ValueTask<Result<LinearProjectUpdateRow?>> ProjectUpdate(LinearSettings settings, ExternalId updateId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var data = await Read(settings, "LiveProjectUpdate", updateId.Value, new LinearLiveProjectUpdateData(), cancellationToken).ConfigureAwait(false);
        if (data.IsError)
        {
            return data.Error;
        }

        return Results.Success(data.Value.ProjectUpdate is { } update ? LinearProjectViews.Row(update) : null);
    }

    private static bool Listed(LinearSettings settings, LinearProjectView project) =>
        settings.Teams.Count == 0 || project.TeamKeys.Any(key => settings.Teams.Contains(key, StringComparer.Ordinal));

    // why: Linear answers a missing record with a GraphQL error, which the client maps to 073; here that is an answer ('none'), not a failure
    private async ValueTask<Result<T>> Read<T>(LinearSettings settings, string operation, string id, T none, CancellationToken cancellationToken)
    {
        var data = await linear.CreateClient(settings).Query<T>(operation, LinearFilters.ById(id), linear.Deadline(), cancellationToken).ConfigureAwait(false);
        return data.IsError && data.Error.Code == ContextErrors.LinearRecordNotFound.Code ? none : data;
    }
}
