using Aw.Sindri.Core.Usage;

namespace Aw.Sindri.Infrastructure.Launch.Usage;

/// <summary>How much of Codex is left, as the newest figure in its rollouts says. Not read yet.</summary>
/// <param name="root">The owner's sessions directory; a separate agent home can be another account and is not read.</param>
/// <param name="clock">The clock that says whether a window has started over.</param>
internal sealed class CodexUsageLeft(string root, TimeProvider clock)
{
    internal ProviderUsageLimit Read() => new("codex", root.Length == 0 && clock is null ? UsageLimitState.Unreadable : UsageLimitState.Missing, ObservedAt: null, []);
}
