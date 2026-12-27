using Aw.Kernel;
using Aw.Sindri.Core.Forge;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// The checks on the tips of base branches (issue 6950), shared by every card: many red pull requests stand on one branch. A branch is read at most once in five
/// minutes, whatever it answered, so a new commit and a check that was run again are both seen, and a forge that is down is not asked by every card.
/// </summary>
/// <param name="pulls">Reads the forge.</param>
/// <param name="clock">Says how old a reading is.</param>
internal sealed class BoardBaseChecks(IPullRequests pulls, TimeProvider clock) : IDisposable
{
    private const int Most = 100;
    private static readonly TimeSpan _again = TimeSpan.FromMinutes(5);

    private readonly Dictionary<(string Repo, string Branch), (Result<PullChecks> Read, DateTimeOffset At)> _read = [];

    // why: cards that ask together wait for one reading
    private readonly SemaphoreSlim _one = new(1, 1);

    /// <summary>The checks of the branch's tip; an error when the forge did not answer.</summary>
    internal async ValueTask<Result<PullChecks>> Of(string link, string branch, CancellationToken cancellationToken)
    {
        var key = (link[..link.LastIndexOf('/')], branch);
        await _one.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_read.TryGetValue(key, out var kept) && clock.GetUtcNow() - kept.At < _again)
            {
                return kept.Read;
            }

            var read = await pulls.ChecksAt(link, branch, cancellationToken).ConfigureAwait(false);
            if (_read.Count >= Most)
            {
                _read.Clear();
            }

            _read[key] = (read, clock.GetUtcNow());
            return read;
        }
        finally
        {
            _ = _one.Release();
        }
    }

    public void Dispose() => _one.Dispose();
}
