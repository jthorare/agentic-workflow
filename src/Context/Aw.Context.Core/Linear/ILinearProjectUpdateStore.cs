using Aw.Kernel;

namespace Aw.Context.Core.Linear;

/// <summary>Where the project updates the owner posts are kept (migration 0038): written when Linear confirms an update, read newest first for a project.</summary>
public interface ILinearProjectUpdateStore
{
    /// <summary>Keeps one update; the same id twice keeps the later write.</summary>
    /// <param name="update">The update.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>Unit, or the store's error.</returns>
    public ValueTask<Result<Unit>> Put(LinearProjectUpdateRow update, CancellationToken cancellationToken);

    /// <summary>Reads a project's updates, newest first.</summary>
    /// <param name="projectId">Linear's id of the project.</param>
    /// <param name="limit">The most to return.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The updates (none for a project with none); the store's error.</returns>
    public ValueTask<Result<IReadOnlyList<LinearProjectUpdateRow>>> ForProject(Aw.Context.Core.Sources.ExternalId projectId, int limit, CancellationToken cancellationToken);
}
