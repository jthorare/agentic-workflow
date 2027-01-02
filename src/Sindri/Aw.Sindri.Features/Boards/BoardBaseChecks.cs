using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Sindri.Core.Forge;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// The newest commits of base branches and their checks (issue 6950), shared by every card: many red pull requests stand on one branch. A branch is read at
/// most once in five minutes, whatever it answered, so a new commit and a check that was run again are both seen, and a forge that is down is not asked by every card.
/// </summary>
/// <param name="pulls">Reads the forge.</param>
/// <param name="clock">Says how old a reading is.</param>
[AwService(AwServiceLifetime.Singleton)]
internal sealed class BoardBaseChecks(IPullRequests pulls, TimeProvider clock)
{
    private const int Most = 100;
    private static readonly TimeSpan _again = TimeSpan.FromMinutes(5);

    private readonly Lock _gate = new();
    private readonly Dictionary<(string Repo, string Branch), (Task<Result<IReadOnlyList<BranchCommitChecks>>> Read, DateTimeOffset At)> _read = [];

    /// <summary>The branch's newest commits; an error when the forge did not answer.</summary>
    internal Task<Result<IReadOnlyList<BranchCommitChecks>>> Of(string link, string branch, CancellationToken cancellationToken)
    {
        var key = (link[..link.LastIndexOf('/')], branch);
        lock (_gate)
        {
            var now = clock.GetUtcNow();
            if (!_read.TryGetValue(key, out var kept) || now - kept.At >= _again || kept.Read.IsFaulted || kept.Read.IsCanceled)
            {
                if (_read.Count >= Most)
                {
                    _read.Clear();
                }

                // why: cards that ask together share one read, so the first one to give up must not end it for the others
                kept = (pulls.RecentChecks(link, branch, CancellationToken.None).AsTask(), now);
                _read[key] = kept;
            }

            return kept.Read.WaitAsync(cancellationToken);
        }
    }
}
