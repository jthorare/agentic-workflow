using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Mate;

namespace Aw.Sindri.Testing.Mate;

/// <summary>The in-memory Mate forwarder: listens on the port it was given, or fails like a listener that could not bind when given none.</summary>
/// <param name="port">The port it reports, or null for a forwarder that cannot listen.</param>
/// <param name="registry">The launch registry when a test rotates launches, or null to use a fixed launch.</param>
public sealed class FakeMateForwarder(int? port, IMateLaunch? registry = null) : IMateForwarder
{
    /// <inheritdoc />
    public LaunchId? Launch => registry is null ? A.FirstLaunchId : registry.Current?.Launch;

    /// <summary>The port it reports.</summary>
    public int? Port => port;

    /// <inheritdoc />
    public ValueTask<Result<int>> EnsureStarted(CancellationToken cancellationToken) =>
        ValueTask.FromResult<Result<int>>(port is { } p ? p : SindriErrors.MateForwarderDown.With("fake: no port"));
}
