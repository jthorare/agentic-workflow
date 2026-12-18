using Aw.Sindri.Core.Health;

namespace Aw.Sindri.Features.CodeIndexReads;

/// <summary>
/// Short-lived process-wide cache for <see cref="CodeIndexHealth"/> so frequent GET /sindri/status polls
/// (driven by UI SSE bursts) don't block for seconds re-probing every repo's code index on every tick.
/// </summary>
internal sealed class CodeIndexHealthCache(TimeProvider clock)
{
    internal static readonly TimeSpan Ttl = TimeSpan.FromSeconds(15);

    private readonly Lock _gate = new();
    private string? _key;
    private DateTimeOffset _until;
    private IReadOnlyList<HealthProblem>? _problems;

    internal bool TryGet(string key, out IReadOnlyList<HealthProblem> problems)
    {
        lock (_gate)
        {
            if (_problems is not null && string.Equals(_key, key, StringComparison.Ordinal) && clock.GetUtcNow() < _until)
            {
                problems = _problems;
                return true;
            }
        }

        problems = [];
        return false;
    }

    internal void Set(string key, IReadOnlyList<HealthProblem> problems)
    {
        lock (_gate)
        {
            _key = key;
            _problems = problems;
            _until = clock.GetUtcNow() + Ttl;
        }
    }
}
