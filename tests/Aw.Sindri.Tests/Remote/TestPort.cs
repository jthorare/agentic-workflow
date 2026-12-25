using Aw.Sindri.Host.Remote;

namespace Aw.Sindri.Tests.Remote;

/// <summary>
/// Hands out loopback ports for the remote port's tests. Asking the system for port 0 and releasing it isn't safe: any connection of a test that runs at the same time can be given that
/// port before the test binds it. These come from below the range Linux (32768) and macOS (49152) hand out by themselves, each one once per test process.
/// The look is the product's own, which never listens: a listening probe lived on in a child process for an instant and refused the host's bind (#6572).
/// </summary>
internal static class TestPort
{
    private const int First = 20_000;
    private const int Count = 12_000;

    private static int _next = Environment.ProcessId * 37 % Count;   // two test processes at once start in different places

    /// <summary>A port nothing listens on.</summary>
    internal static int Free()
    {
        for (var attempt = 0; attempt < Count; attempt++)
        {
            var port = First + ((Interlocked.Increment(ref _next) & int.MaxValue) % Count);
            if (!LoopbackPortProbe.Held(port))
            {
                return port;
            }
        }

        throw new InvalidOperationException("no free port for the test");
    }
}
