using Aw.Kernel;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Tunnel;

namespace Aw.Sindri.Testing.Tunnel;

/// <summary>The hosts folder in memory, held to <see cref="RemoteHostStoreContract"/>. Every entry ever saved is kept, so a test can read the order of the writes.</summary>
public sealed class InMemoryRemoteHostStore : IRemoteHostStore
{
    private readonly Dictionary<string, RemoteHostEntry> _entries = new(StringComparer.Ordinal);
    private readonly Dictionary<string, DeviceToken> _tokens = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ControlEndpoint> _published = new(StringComparer.Ordinal);
    private readonly HashSet<string> _held = new(StringComparer.Ordinal);

    /// <summary>Gets every entry saved, oldest first.</summary>
    public IList<RemoteHostEntry> Saves { get; } = [];

    /// <summary>Gets the host's 'control.json', or null while its tunnel is down.</summary>
    /// <param name="host">The host.</param>
    /// <returns>The endpoint.</returns>
    public ControlEndpoint? Published(string host) => _published.GetValueOrDefault(host);

    /// <inheritdoc />
    public Result<IReadOnlyList<RemoteHostEntry>> List() => Results.Success<IReadOnlyList<RemoteHostEntry>>([.. _entries.Values.OrderBy(static e => e.Host, StringComparer.Ordinal)]);

    /// <inheritdoc />
    public Result<RemoteHostEntry?> Find(SshHost host) => Results.Success(_entries.GetValueOrDefault(host.Value));

    /// <inheritdoc />
    public Result<IDisposable?> Hold(SshHost host) => Results.Success<IDisposable?>(_held.Add(host.Value) ? new Held(_held, host.Value) : null);

    /// <inheritdoc />
    public Result<Unit> Save(RemoteHostEntry entry)
    {
        if (SshHost.Parse(entry.Host) is { IsError: true } bad)
        {
            return bad.Error;
        }

        _entries[entry.Host] = entry;
        Saves.Add(entry);
        return Unit.Value;
    }

    /// <inheritdoc />
    public Result<DeviceToken?> Token(SshHost host) => Results.Success(_tokens.GetValueOrDefault(host.Value));

    /// <inheritdoc />
    public Result<Unit> SaveToken(SshHost host, DeviceToken? token)
    {
        if (token is null)
        {
            _ = _tokens.Remove(host.Value);
        }
        else
        {
            _tokens[host.Value] = token;
        }

        return Unit.Value;
    }

    /// <inheritdoc />
    public Result<Unit> Publish(SshHost host, ControlEndpoint? endpoint)
    {
        if (endpoint is null)
        {
            _ = _published.Remove(host.Value);
        }
        else
        {
            _published[host.Value] = endpoint;
        }

        return Unit.Value;
    }

    /// <inheritdoc />
    public Result<Unit> Forget(SshHost host)
    {
        _ = _entries.Remove(host.Value);
        _ = _tokens.Remove(host.Value);
        _ = _published.Remove(host.Value);
        return Unit.Value;
    }

    private sealed class Held(HashSet<string> held, string host) : IDisposable
    {
        public void Dispose() => _ = held.Remove(host);
    }
}
