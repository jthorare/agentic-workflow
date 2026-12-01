using Aw.Kernel;

namespace Aw.Meta.Core.Ports;

/// <summary>The retry guard's state files and the problem feed files, one per session ($AW_STATE_DIR/retry-guard/&lt;session&gt;.json; docs/hooks/retry-guard.md). Meta only reads them.</summary>
public interface IRetryGuardFiles
{
    /// <summary>Reads one session's state file as text.</summary>
    /// <param name="session">The session id, already checked against the retry guard's session id pattern.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The file's text, or null when the session has no state file.</returns>
    public ValueTask<Result<string?>> Read(string session, CancellationToken cancellationToken);

    /// <summary>Reads the problem feed files of one session: every $AW_STATE_DIR/problem-feed/&lt;producer&gt;/&lt;session&gt;.json (docs/hooks/problem-feed.md).</summary>
    /// <param name="session">The session id, already checked against the retry guard's session id pattern.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>One entry per feed file, by producer name; none when the session has no feed file. A file that is there and cannot be read comes back with null text.</returns>
    public ValueTask<Result<IReadOnlyList<ProblemFeedFile>>> ReadFeeds(string session, CancellationToken cancellationToken);
}
