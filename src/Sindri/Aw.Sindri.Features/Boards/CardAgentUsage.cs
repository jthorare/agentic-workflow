using System.Globalization;
using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Usage;

namespace Aw.Sindri.Features.Boards;

/// <summary>Usage and daily budget checks for a card's successor agent before switching (issue 5696).</summary>
[AwService(AwServiceLifetime.Scoped)]
internal sealed class CardAgentUsage(IEnumerable<IUsageLimitReader> left, ILaunchSpend spend, IApprovedProfile profile, TimeProvider clock)
{
    /// <summary>SND-WAKE-010 when a usage figure says the agent is out of usage, or SND-LAUNCH-010 when it is past its daily budget; null otherwise.</summary>
    internal async ValueTask<Error?> Refusal(string agent, CancellationToken cancellationToken)
    {
        if (UsedUpUntil(agent) is { } until)
        {
            var name = CardAgents.Name(agent);
            return SindriErrors.WakeOutOfUsage.With(string.Create(CultureInfo.InvariantCulture, $"{name} is out of usage until {until.UtcDateTime:yyyy-MM-dd HH:mm} UTC, so nothing was switched (fix: wait, or pick another agent)"));
        }

        return await Budget(AgentId.From(agent), cancellationToken).ConfigureAwait(false);
    }

    // why: the launch refuses an agent past its daily budget, and by then the old agent is gone
    private async ValueTask<Error?> Budget(AgentId agent, CancellationToken cancellationToken)
    {
        var approved = await profile.Latest(cancellationToken).ConfigureAwait(false);
        var spent = approved.IsError ? approved.Error : await spend.Today(agent, cancellationToken).ConfigureAwait(false);
        return spent.IsError ? spent.Error : LaunchBudgets.Refusal(LaunchBudgets.Of(approved.Value?.Profile.Agents, agent, spent.Value), agent);
    }

    // why: a window with no reset time, or one that has started over, says nothing about now, and an agent without a figure is not refused
    internal DateTimeOffset? UsedUpUntil(string agent) =>
        left.Select(static r => r.Read())
            .Where(l => l.State == UsageLimitState.Ok && string.Equals(l.Provider, agent, StringComparison.Ordinal))
            .SelectMany(static l => l.Windows)
            .Where(w => w is { UsedPct: >= 100, ResetsAt: { } at } && at > clock.GetUtcNow())
            .Max(static w => w.ResetsAt);
}
