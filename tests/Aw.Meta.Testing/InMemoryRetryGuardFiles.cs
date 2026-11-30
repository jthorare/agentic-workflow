using Aw.Kernel;
using Aw.Meta.Core;
using Aw.Meta.Core.Ports;

namespace Aw.Meta.Testing;

/// <summary>The in-memory IRetryGuardFiles: the one fake, kept honest by RetryGuardFilesContract.</summary>
public sealed class InMemoryRetryGuardFiles : IRetryGuardFiles
{
    private readonly Dictionary<string, string> _files = new(StringComparer.Ordinal);
    private readonly HashSet<string> _broken = new(StringComparer.Ordinal);

    /// <summary>Writes a session's state file.</summary>
    /// <param name="session">The session id.</param>
    /// <param name="text">The file's text.</param>
    public void Put(string session, string text) => _files[session] = text;

    /// <summary>Removes a session's state file.</summary>
    /// <param name="session">The session id.</param>
    public void Remove(string session) => _ = _files.Remove(session);

    /// <summary>Makes a session's state file fail every read, as a file the process may not open does.</summary>
    /// <param name="session">The session id.</param>
    public void Break(string session) => _ = _broken.Add(session);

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
