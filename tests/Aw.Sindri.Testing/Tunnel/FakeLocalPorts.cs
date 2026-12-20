using Aw.Sindri.Core.Tunnel;

namespace Aw.Sindri.Testing.Tunnel;

/// <summary>Loopback ports from a list: <see cref="Taken"/> are busy, <see cref="Free"/> hands out 50001, 50002 and so on.</summary>
public sealed class FakeLocalPorts : ILocalPorts
{
    private int _next = 50001;

    /// <summary>Gets the ports something else listens on.</summary>
    public HashSet<int> Taken { get; } = [];

    /// <inheritdoc />
    public bool IsFree(int port) => !Taken.Contains(port);

    /// <inheritdoc />
    public int Free() => _next++;
}
