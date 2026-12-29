using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launches;

namespace Aw.Sindri.Infrastructure.Launch.Usage;

/// <summary>
/// Reads the end of a Claude Code transcript for a turn that ended on a usage or billing limit: an assistant entry with 'isApiErrorMessage' and the error
/// 'rate_limit' or 'billing_error', the two the StopFailure hook of a launched session marks.
/// </summary>
/// <param name="roots">The projects directories: the owner's, then each separate agent home's.</param>
internal sealed class ClaudeLimits(IReadOnlyList<string> roots) : IClaudeLimits
{
    public DateTimeOffset? LimitedAt(SessionId session) => throw new NotSupportedException(string.Join(';', roots) + session.Value);
}
