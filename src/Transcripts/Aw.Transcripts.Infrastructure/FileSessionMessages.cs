using System.Diagnostics.CodeAnalysis;
using Aw.Transcripts.Core;
using Aw.Transcripts.Core.Messages;
using Aw.Transcripts.Core.Ports;
using Aw.Transcripts.Infrastructure.Files;
using Aw.Transcripts.Infrastructure.Reading;

namespace Aw.Transcripts.Infrastructure;

/// <summary>
/// <see cref="ISessionMessages"/> over the transcript files. It remembers the files of the last <see cref="Kept"/> sessions asked for and reads only what was
/// added since, because finding a file stats every transcript under the roots.
/// </summary>
/// <param name="settings">The roots.</param>
/// <param name="reader">Makes the provider's line reader.</param>
/// <param name="clock">Spaces out the searches for a file that isn't there.</param>
internal sealed class FileSessionMessages(TranscriptsSettings settings, TranscriptFileReader reader, TimeProvider clock) : ISessionMessages
{
    // why: several chats are open at once, the Mate's among them; a held file costs memory, so only a few are kept
    private const int Kept = 8;

    // why: a miss is only a time, and every session without a file that drops out is searched again at each read
    private const int Missed = 64;

    private static readonly TimeSpan _searchEvery = TimeSpan.FromSeconds(5);

    // why: held for the two lists only, never for a search or a read, so one chat can't hold up another's
    private readonly Lock _lists = new();
    private readonly RecentBySession<DateTimeOffset> _missed = new(Missed);
    private readonly RecentBySession<Held> _followed = new(Kept);

    public ValueTask<SessionMessages?> Read(string agentSession, long? after, int most, CancellationToken cancellationToken) =>
        Following(agentSession, file => file.Page(after, most, cancellationToken), cancellationToken);

    public ValueTask<SessionMessages?> ReadBefore(string agentSession, long before, int most, CancellationToken cancellationToken) =>
        Following(agentSession, file => file.PageBefore(before, most, cancellationToken), cancellationToken);

    private async ValueTask<SessionMessages?> Following(string agentSession, Func<IFollowed, ValueTask<SessionMessages?>> page, CancellationToken cancellationToken)
    {
        if (Followed(agentSession) is not { } held)
        {
            return null;
        }

        await held.Gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var followed = await held.File.Follow(cancellationToken).ConfigureAwait(false);
            Keep(agentSession, held, followed);
            return followed && await page(held.File).ConfigureAwait(false) is { } got ? got with { Provider = held.Provider } : null;
        }
        finally
        {
            _ = held.Gate.Release();
        }
    }

    // why: a file is kept only once it was read, so one that can't be read drops no other session
    private void Keep(string agentSession, Held held, bool followed)
    {
        lock (_lists)
        {
            if (followed)
            {
                _followed.Set(agentSession, held);
                _missed.Remove(agentSession);
                return;
            }

            // the file went away or can't be read: the next call searches again
            _followed.Remove(agentSession);
            _missed.Set(agentSession, clock.GetUtcNow());
        }
    }

    private Held? Followed(string agentSession)
    {
        lock (_lists)
        {
            if (_followed.TryGet(agentSession, out var known))
            {
                return known;
            }

            if (agentSession.Length == 0 || (_missed.TryGet(agentSession, out var at) && clock.GetUtcNow() - at < _searchEvery))
            {
                return null;
            }
        }

        var found = TranscriptFileFinder.Find(settings.Roots).Where(f => Holds(f, agentSession)).MaxBy(static f => f.ModifiedAt);
        if (found is not null)
        {
            return new Held(reader.Following(found), found.Provider);
        }

        lock (_lists)
        {
            _missed.Set(agentSession, clock.GetUtcNow());
        }

        return null;
    }

    // why: the whole id, never its end alone, so a short made-up id can't open someone else's transcript
    private static bool Holds(TranscriptFile file, string agentSession)
    {
        var name = Path.GetFileNameWithoutExtension(file.Path);
        return !file.IsSubagentByPlace && file.Provider switch
        {
            TranscriptProvider.ClaudeCode => string.Equals(name, agentSession, StringComparison.OrdinalIgnoreCase),
            TranscriptProvider.Codex => Guid.TryParseExact(agentSession, "D", out _) && name.EndsWith("-" + agentSession, StringComparison.OrdinalIgnoreCase),
            TranscriptProvider.Antigravity => Guid.TryParseExact(agentSession, "D", out _) && string.Equals(name, agentSession, StringComparison.OrdinalIgnoreCase),
            TranscriptProvider.Cursor => false,
            _ => false,
        };
    }

    // why: a followed file is read by one caller at a time
    [SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable", Justification = "Its wait handle is never made, and a dropped entry may still be in a read.")]
    private sealed class Held(IFollowed file, TranscriptProvider provider)
    {
        public IFollowed File { get; } = file;

        public TranscriptProvider Provider { get; } = provider;

        public SemaphoreSlim Gate { get; } = new(1, 1);
    }
}
