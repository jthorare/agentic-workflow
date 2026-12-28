using Aw.Kernel;
using Aw.Sindri.Core.Sessions;

namespace Aw.Sindri.Testing;

/// <summary>The aw:fleet hook's state files in memory; records what a prune asked for.</summary>
public sealed class FakeFleetStates : IFleetStates
{
    private readonly List<FleetStateFile> _files = [];
    private readonly List<IReadOnlyCollection<SessionRef>> _prunes = [];
    private Error? _readError;

    /// <summary>The live sets the collector passed to <see cref="Prune"/>.</summary>
    public IReadOnlyList<IReadOnlyCollection<SessionRef>> Prunes => _prunes;

    /// <summary>How many times either <see cref="Read(CancellationToken)"/> overload was called.</summary>
    public int ReadCalls { get; private set; }

    /// <summary>Writes a state file; as on disk, a session has one, so it takes the place of the session's file before it.</summary>
    /// <param name="file">The file.</param>
    /// <returns>These states.</returns>
    public FakeFleetStates With(FleetStateFile file)
    {
        _ = _files.RemoveAll(f => f.Provider.Equals(file.Provider) && f.Session.Equals(file.Session));
        _files.Add(file);
        return this;
    }

    /// <summary>Causes subsequent reads to return <paramref name="error"/> (or clears the failure when null).</summary>
    /// <param name="error">The error to return, or null to succeed.</param>
    /// <returns>These states.</returns>
    public FakeFleetStates Fail(Error? error)
    {
        _readError = error;
        return this;
    }

    /// <inheritdoc/>
    public Result<IReadOnlyList<FleetStateFile>> Read(CancellationToken cancellationToken)
    {
        ReadCalls++;
        return _readError is { } error ? error : Results.Success<IReadOnlyList<FleetStateFile>>([.. _files]);
    }

    /// <inheritdoc/>
    public Result<IReadOnlyList<FleetStateFile>> Read(IReadOnlyCollection<SessionRef> sessions, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(sessions);
        ReadCalls++;
        if (_readError is { } error)
        {
            return error;
        }

        var wanted = sessions.ToHashSet();
        return Results.Success<IReadOnlyList<FleetStateFile>>([.. _files.Where(f => wanted.Contains(new SessionRef(f.Provider, f.Session)))]);
    }

    /// <inheritdoc/>
    public int Prune(IReadOnlyCollection<SessionRef> live, DateTimeOffset now)
    {
        _prunes.Add(live);
        return 0;
    }
}
