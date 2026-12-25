namespace Aw.Context.Core.Linear;

/// <summary>Everything the Linear filters offer, as last stored: the choices of all teams at once.</summary>
/// <param name="WorkspaceUrlKey">The workspace's URL key ('acme' in linear.app/acme); null until a tick stored it.</param>
/// <param name="Teams">The teams with their states, cycles, members and labels.</param>
/// <param name="Projects">The projects by name.</param>
/// <param name="Initiatives">The initiatives by name.</param>
/// <param name="Parts">One entry per <see cref="LinearLookupPart"/>, in the enum's order: when it was last read and, when its last read failed, the code.</param>
public sealed record LinearFilterChoices(
    string? WorkspaceUrlKey,
    IReadOnlyList<LinearTeamLookups> Teams,
    IReadOnlyList<LinearLookupProject> Projects,
    IReadOnlyList<LinearLookupInitiative> Initiatives,
    IReadOnlyList<LinearLookupPartState> Parts)
{
    /// <summary>Nothing stored: no row in any list, and every part never read.</summary>
    public static LinearFilterChoices Empty { get; } = new(WorkspaceUrlKey: null, [], [], [], [.. Enum.GetValues<LinearLookupPart>().Select(static p => new LinearLookupPartState(p, SyncedAt: null, Code: null))]);
}
