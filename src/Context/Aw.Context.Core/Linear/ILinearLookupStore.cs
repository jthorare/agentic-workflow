using Aw.Context.Core.Sources;
using Aw.Kernel;

namespace Aw.Context.Core.Linear;

/// <summary>Where the pickers' data is kept: one small table each for states, cycles, members and labels (spec 2026-11-04 §4.2), and the projects and initiatives the filters offer. A failed read never removes a row.</summary>
public interface ILinearLookupStore
{
    /// <summary>Replaces everything the store holds for one team, in one transaction: rows Linear no longer lists are gone.</summary>
    /// <param name="team">The team and its states, cycles, members and labels.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>Unit, or the store's error.</returns>
    public ValueTask<Result<Unit>> ReplaceTeam(LinearTeamLookups team, CancellationToken cancellationToken);

    /// <summary>Reads what the store holds for one team: states by position, cycles by start, members and labels by name.</summary>
    /// <param name="teamKey">The team's key, 'ENG'.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The team's lists, or null when none was ever stored for that key; the store's error.</returns>
    public ValueTask<Result<LinearTeamLookups?>> Team(string teamKey, CancellationToken cancellationToken);

    /// <summary>Ends a whole read of the teams: the teams not in <paramref name="teams"/> go with their lists, and the part counts as read.</summary>
    /// <param name="teams">The Linear ids of every team the read returned.</param>
    /// <param name="at">When the read ended.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>Unit, or the store's error.</returns>
    public ValueTask<Result<Unit>> KeepTeams(IReadOnlyList<ExternalId> teams, DateTimeOffset at, CancellationToken cancellationToken);

    /// <summary>Replaces every project and its team links, in one transaction, and counts the part as read.</summary>
    /// <param name="projects">Every project of a whole read.</param>
    /// <param name="at">When the read ended.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>Unit, or the store's error.</returns>
    public ValueTask<Result<Unit>> ReplaceProjects(IReadOnlyList<LinearLookupProject> projects, DateTimeOffset at, CancellationToken cancellationToken);

    /// <summary>Replaces every initiative and its project links, in one transaction, and counts the part as read.</summary>
    /// <param name="initiatives">Every initiative of a whole read.</param>
    /// <param name="at">When the read ended.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>Unit, or the store's error.</returns>
    public ValueTask<Result<Unit>> ReplaceInitiatives(IReadOnlyList<LinearLookupInitiative> initiatives, DateTimeOffset at, CancellationToken cancellationToken);

    /// <summary>Keeps the code of a part's failed read beside the rows of its last good one. The next good read clears it.</summary>
    /// <param name="part">The part that failed.</param>
    /// <param name="code">The error's code.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>Unit, or the store's error.</returns>
    public ValueTask<Result<Unit>> KeepFailure(LinearLookupPart part, string code, CancellationToken cancellationToken);

    /// <summary>Reads everything stored: every team by key with its lists as <see cref="Team"/> orders them, projects and initiatives by name, and each part's state.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The choices, <see cref="LinearFilterChoices.Empty"/> when nothing was ever stored; the store's error.</returns>
    public ValueTask<Result<LinearFilterChoices>> Choices(CancellationToken cancellationToken);

    /// <summary>Keeps the workspace's URL key. When another key was stored, the rows of that workspace go in the same transaction: teams with their lists, projects, initiatives and each part's state.</summary>
    /// <param name="urlKey">The key, 'acme'.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>Unit, or the store's error.</returns>
    public ValueTask<Result<Unit>> ReplaceWorkspaceUrlKey(string urlKey, CancellationToken cancellationToken);

    /// <summary>Reads the workspace's URL key.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The key, or null when none was ever stored; the store's error.</returns>
    public ValueTask<Result<string?>> WorkspaceUrlKey(CancellationToken cancellationToken);
}
