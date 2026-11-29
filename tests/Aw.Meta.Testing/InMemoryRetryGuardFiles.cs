using Aw.Kernel;
using Aw.Meta.Core.Ports;

namespace Aw.Meta.Testing;

/// <summary>The in-memory IRetryGuardFiles: the one fake, kept honest by RetryGuardFilesContract.</summary>
public sealed class InMemoryRetryGuardFiles : IRetryGuardFiles
{
    private readonly Dictionary<string, string> _files = new(StringComparer.Ordinal);

    /// <summary>Writes a session's state file.</summary>
    /// <param name="session">The session id.</param>
    /// <param name="text">The file's text.</param>
    public void Put(string session, string text) => _files[session] = text;

    /// <summary>Removes a session's state file.</summary>
    /// <param name="session">The session id.</param>
    public void Remove(string session) => _ = _files.Remove(session);

    /// <inheritdoc />
    public ValueTask<Result<string?>> Read(string session, CancellationToken cancellationToken) => Done.Of(_files.GetValueOrDefault(session));
}
