using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Mate;

namespace Aw.Sindri.Tests.Mate;

/// <summary>The agents a test says are at their usage limit.</summary>
internal sealed class FakeMateLimits : IMateLimits
{
    public HashSet<string> Out { get; } = new(StringComparer.Ordinal);

    public bool Hit(AgentId agent, DateTimeOffset? since) => Out.Contains(agent.Value);
}
