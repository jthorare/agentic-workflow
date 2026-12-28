using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Secrets;

namespace Aw.Sindri.Tests.LinearIssues;

/// <summary>Sign-ins that all resolve to a made-up token, each after 300 ms (what the macOS keychain's program takes on a busy computer), counted.</summary>
internal sealed class SlowSecretPointers : ISecretPointers
{
    private int _lookups;

    /// <summary>Gets how many sign-ins were looked up.</summary>
    internal int Lookups => Volatile.Read(ref _lookups);

    public Result<string> Resolve(SecretPointer secretPointer)
    {
        _ = Interlocked.Increment(ref _lookups);
        RealTime.Sleep(TimeSpan.FromMilliseconds(300));
        return "made-up-token";
    }
}
