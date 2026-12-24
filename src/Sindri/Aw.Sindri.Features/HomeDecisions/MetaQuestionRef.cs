using System.Globalization;
using Aw.Sindri.Core.Home;

namespace Aw.Sindri.Features.HomeDecisions;

/// <summary>Which aw-meta question a decision row is: the team and the number in 'meta:&lt;team&gt;/q&lt;number&gt;' (<see cref="HomeDecisionIdentity.MetaQuestion"/>).</summary>
/// <param name="Team">The team the question was read from.</param>
/// <param name="Number">The question's number, above 0.</param>
internal sealed record MetaQuestionRef(string Team, int Number)
{
    /// <summary>The question a decision is, or null for any other decision (a workflow question, a PR blocker, a health alert). A team that fails <see cref="MetaQueryRules.TeamProblem"/> is no question.</summary>
    /// <param name="decision">The row's decision.</param>
    /// <returns>The question, or null.</returns>
    internal static MetaQuestionRef? Of(HomeDecision? decision)
    {
        if (decision is null || HomeDecisionIdentity.MetaTeamOf(decision.Key) is not { } team || MetaQueryRules.TeamProblem(team) is not null)
        {
            return null;
        }

        var tail = decision.Key[HomeDecisionIdentity.MetaTeam(team).Length..];
        return tail.StartsWith('q') && int.TryParse(tail.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number > 0 ? new MetaQuestionRef(team, number) : null;
    }
}
