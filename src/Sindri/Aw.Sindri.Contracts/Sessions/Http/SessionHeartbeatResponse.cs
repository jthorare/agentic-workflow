using Aw.Sindri.Contracts.Ids;

namespace Aw.Sindri.Contracts.Sessions.Http;

/// <summary>The SessionHeartbeat response.</summary>
/// <param name="Launch">The launch the heartbeat was for.</param>
public sealed record SessionHeartbeatResponse(LaunchId Launch);
