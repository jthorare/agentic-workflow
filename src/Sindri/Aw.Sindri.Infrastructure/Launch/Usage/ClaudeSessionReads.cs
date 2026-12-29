using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launches;

namespace Aw.Sindri.Infrastructure.Launch.Usage;

/// <summary>
/// What each asked-for Claude Code session used in all, over its whole life. The sampler asks every minute for every live launch, so the bytes already read of a transcript stay read and only what was appended
/// is parsed (#5742). Kept apart from the reader's day window, which drops the transcripts of a session that is idle since yesterday.
/// </summary>
/// <param name="roots">The projects directories.</param>
#pragma warning disable CA1001 // the semaphore is never waited on through a handle, so it holds nothing to release; the reader lives as long as the process
internal sealed class ClaudeSessionReads(IReadOnlyList<string> roots)
{
    private const int MaxFiles = 4096;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly Dictionary<string, FileState> _files = new(StringComparer.Ordinal);

    /// <summary>The tokens of one session, per model.</summary>
    /// <param name="session">The session.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>One row per model; none for a session with no transcript.</returns>
    public async ValueTask<IReadOnlyList<ModelTokens>> Read(SessionId session, CancellationToken cancellationToken)
    {
        await Task.Yield();   // the directory look below never runs on the caller's thread
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_files.Count >= MaxFiles)
            {
                _files.Clear();   // ended sessions are never asked for again; the live ones are read whole once more
            }

            var byMessage = new Dictionary<string, ModelTokens>(StringComparer.Ordinal);
            foreach (var path in TranscriptFiles.OfSession(roots, session.Value))
            {
                var state = _files.TryGetValue(path, out var known) ? known : _files[path] = new FileState();
                await ClaudeCodeUsage.Refresh(path, state, cancellationToken).ConfigureAwait(false);
                state.MarkSaved();   // nothing is saved from here, so nothing may pile up in the changed ids
                foreach (var (id, message) in state.Messages)
                {
                    byMessage[id] = message.Tokens;
                }
            }

            return UsageJson.PerModel(byMessage.Values);
        }
        finally
        {
            _ = _gate.Release();
        }
    }
}
