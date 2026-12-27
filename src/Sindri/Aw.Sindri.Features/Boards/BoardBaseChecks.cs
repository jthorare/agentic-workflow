using System.Collections.Concurrent;
using Aw.Kernel;
using Aw.Sindri.Core.Forge;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// The checks of base branch tips (issue 6950), read once per tip and shared by every card: many red pull requests stand on one base. A tip with a check still
/// running is read again. A check that is run again on the same tip is seen when the base moves or Sindri starts again.
/// </summary>
/// <param name="pulls">Reads the forge.</param>
internal sealed class BoardBaseChecks(IPullRequests pulls)
{
    private const int Most = 100;
    private readonly ConcurrentDictionary<(string Repo, string Sha), PullChecks> _settled = new();

    /// <summary>The checks of the tip; an error when the forge does not answer.</summary>
    internal async ValueTask<Result<PullChecks>> Of(string link, string sha, CancellationToken cancellationToken)
    {
        var key = (link[..link.LastIndexOf('/')], sha);
        if (_settled.TryGetValue(key, out var kept))
        {
            return kept;
        }

        var read = await pulls.ChecksAt(link, sha, cancellationToken).ConfigureAwait(false);
        if (read.IsSuccess && read.Value.Pending == 0 && read.Value.State != PullChecksState.None)
        {
            if (_settled.Count >= Most)
            {
                _settled.Clear();
            }

            _settled[key] = read.Value;
        }

        return read;
    }
}
