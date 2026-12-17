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
            found = [.. members.Where(m => string.Equals(m.Name, asked, StringComparison.OrdinalIgnoreCase))];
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

    /// <summary>Reads an opened lead, which may be the stored name, as the id to compare with Linear's lead.</summary>
    /// <param name="opened">A Linear id, or the lead's name as Sindri stores it.</param>
    /// <param name="live">The id of the lead Linear has now, or null for none.</param>
    /// <param name="teams">The stored lookups of the project's teams.</param>
    /// <returns><paramref name="live"/> when <paramref name="opened"/> names that person, or when the lookups know neither of them (a lead who left the team can't be told apart, and must not refuse every edit); else <paramref name="opened"/>.</returns>
    internal static string? Opened(string opened, string? live, IReadOnlyList<LinearLookupsResponse> teams)
    {
        ArgumentNullException.ThrowIfNull(opened);
        ArgumentNullException.ThrowIfNull(teams);
        var asked = opened.Trim();
        if (live is null || Guid.TryParseExact(asked, "D", out _))
        {
            return asked;
        }

        var members = teams.SelectMany(static t => t.Members).ToList();
        var named = members.Where(m => string.Equals(m.Name, asked, StringComparison.OrdinalIgnoreCase)).ToList();
        var known = named.Count > 0 || members.Exists(m => string.Equals(m.Uuid, live, StringComparison.Ordinal));
        return !known || named.Exists(m => string.Equals(m.Uuid, live, StringComparison.Ordinal)) ? live : asked;
    }
}
