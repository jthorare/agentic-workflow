using Aw.Kernel;
using Aw.Sindri.Core.Forge;

namespace Aw.Sindri.Features.RerunReviewChecks;

// why: GitHub lists a check as failed for a moment after it was asked to run again, so a second press would ask twice
internal sealed class RerunGate(TimeProvider clock) : IDisposable
{
    private static readonly TimeSpan _again = TimeSpan.FromMinutes(1);
    private readonly Dictionary<string, DateTimeOffset> _asked = new(StringComparer.Ordinal);
    private readonly SemaphoreSlim _one = new(1, 1);

    /// <summary>The answer of a press within a minute of one the forge took: nothing was asked.</summary>
    internal static PullRerun Recently { get; } = new(0, 0, Refusal: null, StillRunning: false);

    /// <summary>Asks the forge at most once a minute for one commit of one PR; a repeat answers <see cref="Recently"/>.</summary>
    internal async ValueTask<Result<PullRerun>> Once(string key, Func<ValueTask<Result<PullRerun>>> ask, CancellationToken cancellationToken)
    {
        await _one.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_asked.TryGetValue(key, out var at) && clock.GetUtcNow() - at < _again)
            {
                return Recently;
            }

            var ran = await ask().ConfigureAwait(false);
            if (!ran.IsError && ran.Value.Accepted > 0)
            {
                _asked[key] = clock.GetUtcNow();
            }

            return ran;
        }
        finally
        {
            _ = _one.Release();
        }
    }

    /// <inheritdoc />
    public void Dispose() => _one.Dispose();
}
