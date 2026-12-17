using Aw.Kernel;

namespace Aw.Context.Core.Linear;

/// <summary>Reads the pickers' data from Linear: the states, cycles, members and labels of the profile's teams (spec 2026-11-04 §4.2). Owner-only data, read with the read key.</summary>
public interface ILinearLookups
{
    /// <summary>Reads every team the settings name (every team the key sees when they name none).</summary>
    /// <param name="settings">The checked 'context.sources.linear' settings.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>One entry per team, or the source's error (down, refused key).</returns>
    public ValueTask<Result<IReadOnlyList<LinearTeamLookups>>> Fetch(LinearSettings settings, CancellationToken cancellationToken);

    /// <summary>Reads every project the settings' teams can see (every project the key sees when they name none), each with its lead and teams.</summary>
    /// <param name="settings">The checked 'context.sources.linear' settings.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>All of them, or the source's error when any page failed: never a part of the list.</returns>
    public ValueTask<Result<IReadOnlyList<LinearLookupProject>>> FetchProjects(LinearSettings settings, CancellationToken cancellationToken);

    /// <summary>Reads every initiative the key sees, each with its owner, parent and own projects.</summary>
    /// <param name="settings">The checked 'context.sources.linear' settings.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>All of them, or the source's error when any page failed: never a part of the list.</returns>
    public ValueTask<Result<IReadOnlyList<LinearLookupInitiative>>> FetchInitiatives(LinearSettings settings, CancellationToken cancellationToken);

    /// <summary>Reads the workspace's URL key ('organization { urlKey }') with the same read key.</summary>
    /// <param name="settings">The checked 'context.sources.linear' settings.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The key, or null when Linear sends none; the source's error.</returns>
    public ValueTask<Result<string?>> FetchWorkspaceUrlKey(LinearSettings settings, CancellationToken cancellationToken);
}
