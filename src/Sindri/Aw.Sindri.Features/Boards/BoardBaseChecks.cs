using System.Collections.Concurrent;
using Aw.Kernel;
using Aw.Sindri.Core.Forge;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// The checks of base branch tips (issue 6950), shared by every card: many red pull requests stand on one base. A tip whose checks all ended without a failure
/// is read once. Any other tip is read again, at most once in five minutes, so a check that is run again on the same commit is seen.
/// </summary>
/// <param name="pulls">Reads the forge.</param>
/// <param name="clock">Says how old a reading is.</param>
internal sealed class BoardBaseChecks(IPullRequests pulls, TimeProvider clock)
{
    private const int Most = 100;
    private readonly ConcurrentDictionary<(string Repo, string Sha), (PullChecks Checks, DateTimeOffset At)> _read = new();

    private static readonly TimeSpan _again = TimeSpan.FromMinutes(5);

    /// <summary>The checks of the tip; an error when the forge does not answer.</summary>
    internal async ValueTask<Result<PullChecks>> Of(string link, string sha, CancellationToken cancellationToken)
    {
        var key = (link[..link.LastIndexOf('/')], sha);
        if (_read.TryGetValue(key, out var kept) && (Green(kept.Checks) || clock.GetUtcNow() - kept.At < _again))
        {
            return kept.Checks;
        }

        var read = await pulls.ChecksAt(link, sha, cancellationToken).ConfigureAwait(false);
        if (read.IsSuccess)
        {
            if (_read.Count >= Most)
            {
                _read.Clear();
            }

            _read[key] = (read.Value, clock.GetUtcNow());
        }

        return read;
    }

    private static bool Green(PullChecks checks) => checks is { Pending: 0, Failing.Count: 0, State: PullChecksState.Passing };
}
