using Aw.Sindri.Core.Sessions;

namespace Aw.Sindri.Tests.Sessions;

/// <summary>The signaller every test starts with: it throws, so no test can signal a real process of this computer.</summary>
internal sealed class ThrowingSessionSignaller : ISessionSignaller
{
    public bool Terminate(int pid) => throw new InvalidOperationException("a test tried to signal a process");
}
