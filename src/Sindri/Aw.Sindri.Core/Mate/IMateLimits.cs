using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Core.Mate;

/// <summary>Whether the Mate's agent stopped because it is out of usage (issue 5696).</summary>
public interface IMateLimits
{
    /// <summary>Whether the last turn of the Mate that runs ended at a usage limit.</summary>
    /// <param name="agent">The Mate's agent.</param>
    /// <param name="since">When this process started the Mate, or null when it did not.</param>
    /// <returns>True when it did. False also for an agent that gives no sign, such as Antigravity.</returns>
    public bool Hit(AgentId agent, DateTimeOffset? since);
}
