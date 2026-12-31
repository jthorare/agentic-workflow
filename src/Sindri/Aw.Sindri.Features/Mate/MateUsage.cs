using Aw.Kernel.Registration;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Usage;

namespace Aw.Sindri.Features.Mate;

/// <summary>Whether an agent has usage left, as far as it writes that down on this computer (issue 5696).</summary>
/// <param name="readers">One per provider that writes a figure.</param>
/// <param name="clock">The clock.</param>
[AwService(AwServiceLifetime.Scoped)]
internal sealed class MateUsage(IEnumerable<IUsageLimitReader> readers, TimeProvider clock)
{
    /// <summary>Reads what is known of <paramref name="agent"/>.</summary>
    /// <param name="agent">The agent.</param>
    /// <returns>Whether nothing is left, and when it starts over if the agent says so. An agent with no figure counts as having some left.</returns>
    internal (bool Out, DateTimeOffset? Until) Read(AgentId agent)
    {
        var now = clock.GetUtcNow();
        List<UsageWindow> spent = [.. readers.Select(static r => r.Read())
            .Where(l => l.State == UsageLimitState.Ok && string.Equals(l.Provider, agent.Value, StringComparison.Ordinal))
            .SelectMany(static l => l.Windows)
            .Where(w => w.UsedPct >= 100 && (w.ResetsAt is null || w.ResetsAt > now))];
        return (spent.Count > 0, spent.Max(static w => w.ResetsAt));
    }
}
