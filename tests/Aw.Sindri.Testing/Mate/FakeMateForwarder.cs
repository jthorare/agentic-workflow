using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Mate;

namespace Aw.Sindri.Testing.Mate;

/// <summary>The in-memory Mate forwarder: listens on the port it was given, or fails like a listener that could not bind when given none.</summary>
/// <param name="port">The port it reports, or null for a forwarder that cannot listen.</param>
public sealed class FakeMateForwarder(int? port) : IMateForwarder
{
    /// <summary>The port it reports.</summary>
    public int? Port => port;

    /// <inheritdoc />
    public ValueTask<Result<int>> EnsureStarted(CancellationToken cancellationToken) =>
        ValueTask.FromResult<Result<int>>(port is { } p ? p : SindriErrors.MateForwarderDown.With("fake: no port"));
}
