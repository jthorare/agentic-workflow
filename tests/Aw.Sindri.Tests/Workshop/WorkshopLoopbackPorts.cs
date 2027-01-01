namespace Aw.Sindri.Tests.Workshop;

/// <summary>
/// Run these fixtures alone so another test cannot claim a port between the free-port probe and
/// HttpListener.Start, or between runner disposal and the connection-refused assertion.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class WorkshopLoopbackPorts
{
    public const string Name = "Workshop loopback ports";
}
