using System.Net;
using Aw.Kernel.Testing;
using Aw.Sindri.Tests.ApiGoldens;
using static Aw.Sindri.Tests.Callers.CallerRequests;

namespace Aw.Sindri.Tests.ActivateWorkflow;

/// <summary>A session reaches the same activation lookup as the owner. Pause remains owner-only.</summary>
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
[Lane(TestLane.Integration)]
public sealed class SessionRefusalOnTheRealHostTests
{
}
