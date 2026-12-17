using Aw.Context.Core.Sources;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Linear;

namespace Aw.Sindri.Features.LinearIssues;

/// <summary>Reads the lead of a project write: a member of one of the project's teams, by Linear id or by name.</summary>
internal static class LinearProjectLeads
{
    /// <summary>Finds the member <paramref name="lead"/> names.</summary>
    /// <param name="lead">A member's Linear id, or their whole name in any case.</param>
    /// <param name="teams">The stored lookups of the project's teams.</param>
    /// <returns>The member's Linear id; SND-LINEAR-006 when no active member, or more than one, has that name.</returns>
    internal static Result<ExternalId> Find(string lead, IReadOnlyList<LinearLookupsResponse> teams)
    {
        ArgumentNullException.ThrowIfNull(lead);
        ArgumentNullException.ThrowIfNull(teams);
        var asked = lead.Trim();
        var members = teams.SelectMany(static t => t.Members).Where(static m => m.Active).DistinctBy(static m => m.Uuid, StringComparer.Ordinal).ToList();
        var found = members.Where(m => string.Equals(m.Uuid, asked, StringComparison.Ordinal)).ToList();
        if (found.Count == 0)
        {
            found = members.Where(m => string.Equals(m.Name, asked, StringComparison.OrdinalIgnoreCase)).ToList();
        }

        var keys = string.Join(" or ", teams.Select(static t => t.Team.Key));
        return found.Count switch
        {
            0 => SindriErrors.LinearBadValue.With($"lead isn't an active member of {keys} (fix: use a member's whole name or Linear id from the lookups)"),
            1 when ExternalId.TryFrom(found[0].Uuid, out var id) => id,
            1 => SindriErrors.LinearBadValue.With("Sindri holds no usable id for that lead (fix: wait for the next sync)"),
            _ => SindriErrors.LinearBadValue.With($"lead names {found.Count} members of {keys} (fix: use the member's Linear id)"),
        };
    }
}
