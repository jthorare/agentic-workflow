using Aw.Transcripts.Core;
using Aw.Transcripts.Core.Messages;
using Aw.Transcripts.Core.Ports;
using Aw.Transcripts.Infrastructure.Files;
using Aw.Transcripts.Infrastructure.Reading;

namespace Aw.Transcripts.Infrastructure;

/// <summary>
/// <see cref="ISessionMessages"/> over the transcript files. It remembers the file of the last session asked for and reads only what was added since,
/// because finding a file stats every transcript under the roots.
/// </summary>
/// <param name="settings">The roots.</param>
/// <param name="reader">Makes the provider's line reader.</param>
/// <param name="clock">Spaces out the searches for a file that isn't there.</param>
internal sealed class FileSessionMessages(TranscriptsSettings settings, TranscriptFileReader reader, TimeProvider clock) : ISessionMessages, IDisposable
{
    private static readonly TimeSpan _searchEvery = TimeSpan.FromSeconds(5);

    private readonly SemaphoreSlim _oneAtATime = new(1, 1);
    private (string Session, DateTimeOffset At)? _missed;
    private (string Session, FollowedFile File)? _followed;

    public ValueTask<SessionMessages?> Read(string agentSession, long? after, int most, CancellationToken cancellationToken) =>
        Following(agentSession, file => ValueTask.FromResult<SessionMessages?>(file.Page(after, most)), cancellationToken);

    public ValueTask<SessionMessages?> ReadBefore(string agentSession, long before, int most, CancellationToken cancellationToken) =>
        Following(agentSession, file => file.PageBefore(before, most, cancellationToken), cancellationToken);

    public void Dispose() => _oneAtATime.Dispose();

    private async ValueTask<SessionMessages?> Following(string agentSession, Func<FollowedFile, ValueTask<SessionMessages?>> page, CancellationToken cancellationToken)
    {
        await _oneAtATime.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (Followed(agentSession) is not { } file)
            {
                return null;
            }

            if (await file.Follow(cancellationToken).ConfigureAwait(false))
            {
                return await page(file).ConfigureAwait(false);
            }

            // the file went away or can't be read: the next call searches again
            (_followed, _missed) = (null, (agentSession, clock.GetUtcNow()));
            return null;
        }
        finally
        {
            _ = _oneAtATime.Release();
        }
    }

    private FollowedFile? Followed(string agentSession)
    {
        if (_followed is { } known && string.Equals(known.Session, agentSession, StringComparison.Ordinal))
        {
            return known.File;
        }

        if (agentSession.Length == 0 || (_missed is { } miss && string.Equals(miss.Session, agentSession, StringComparison.Ordinal) && clock.GetUtcNow() - miss.At < _searchEvery))
        {
            return null;
        }

        var found = TranscriptFileFinder.Find(settings.Roots).Where(f => Holds(f, agentSession)).MaxBy(static f => f.ModifiedAt);
        if (found is null)
        {
            _missed = (agentSession, clock.GetUtcNow());
            return null;
        }

        var file = new FollowedFile(found, reader);
        (_followed, _missed) = ((agentSession, file), null);
        return file;
    }

    // why: the whole id, never its end alone, so a short made-up id can't open someone else's transcript
    private static bool Holds(TranscriptFile file, string agentSession)
    {
        var name = Path.GetFileNameWithoutExtension(file.Path);
        return !file.IsSubagentByPlace && file.Provider switch
        {
            TranscriptProvider.ClaudeCode => string.Equals(name, agentSession, StringComparison.OrdinalIgnoreCase),
            TranscriptProvider.Codex => Guid.TryParseExact(agentSession, "D", out _) && name.EndsWith("-" + agentSession, StringComparison.OrdinalIgnoreCase),
            TranscriptProvider.Antigravity or TranscriptProvider.Cursor => false,
            _ => false,
        };
    }
}
