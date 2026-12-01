using Aw.Kernel;
using Aw.Meta.Core;
using Aw.Meta.Core.Ports;

namespace Aw.Meta.Testing;

/// <summary>The in-memory IRetryGuardFiles: the one fake, kept honest by RetryGuardFilesContract.</summary>
public sealed class InMemoryRetryGuardFiles : IRetryGuardFiles
{
    private readonly Dictionary<string, string> _files = new(StringComparer.Ordinal);
    private readonly SortedDictionary<(string Producer, string Session), string?> _feeds = [];
    private readonly HashSet<string> _broken = new(StringComparer.Ordinal);

    /// <summary>Writes a session's state file.</summary>
    /// <param name="session">The session id.</param>
    /// <param name="text">The file's text.</param>
    public void Put(string session, string text) => _files[session] = text;

    /// <summary>Writes one producer's problem feed file of a session.</summary>
    /// <param name="producer">The producer's folder name ("context-guard").</param>
    /// <param name="session">The session id.</param>
    /// <param name="text">The file's text; null makes the file exist and fail every read.</param>
    public void PutFeed(string producer, string session, string? text) => _feeds[(producer, session)] = text;

    /// <summary>Removes one producer's problem feed file of a session.</summary>
    /// <param name="producer">The producer's folder name.</param>
    /// <param name="session">The session id.</param>
    public void RemoveFeed(string producer, string session) => _ = _feeds.Remove((producer, session));

    /// <summary>Removes a session's state file.</summary>
    /// <param name="session">The session id.</param>
    public void Remove(string session) => _ = _files.Remove(session);

    /// <summary>Makes a session's state file fail every read, as a file the process may not open does.</summary>
    /// <param name="session">The session id.</param>
    public void Break(string session) => _ = _broken.Add(session);

    /// <inheritdoc />
    public ValueTask<Result<IReadOnlyList<ProblemFeedFile>>> ReadFeeds(string session, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (session.Length == 0 || session.StartsWith('.') || session.Contains('/', StringComparison.Ordinal) || session.Contains('\\', StringComparison.Ordinal))
        {
            return Done.Of<IReadOnlyList<ProblemFeedFile>>([]);
        }

        return Done.Of<IReadOnlyList<ProblemFeedFile>>([.. _feeds.Where(e => string.Equals(e.Key.Session, session, StringComparison.Ordinal)).Select(static e => new ProblemFeedFile(e.Key.Producer, e.Value))]);
    }

    /// <inheritdoc />
    public ValueTask<Result<string?>> Read(string session, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);

        // As the file adapter: an id the hooks never write a file for (empty, a leading dot, a path) has no file, whatever was put.
        if (session.Length == 0 || session.StartsWith('.') || session.Contains('/', StringComparison.Ordinal) || session.Contains('\\', StringComparison.Ordinal))
        {
            return Done.Of<string?>(value: null);
        }

        return _broken.Contains(session)
            ? Done.Failed<string?>(MetaErrors.LogUnreadable.With("the state file of " + session + " cannot be read"))
            : Done.Of(_files.GetValueOrDefault(session));
    }
}
