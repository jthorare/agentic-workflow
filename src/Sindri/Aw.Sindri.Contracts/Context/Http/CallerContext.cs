using Aw.Sindri.Contracts.Home.Http;
using Aw.Sindri.Contracts.Ids;

namespace Aw.Sindri.Contracts.Context.Http;

/// <summary>
/// Who is calling, for the command chain and every event the call records (API spec §2.1, §6). The Host fills it from
/// the request's headers; in-process callers (the host, the scheduler, the engine) fill it themselves. The actor is
/// composed here from the class and the client label, never taken from a header.
/// </summary>
/// <param name="Class">The caller class.</param>
/// <param name="Terminal">True only for a human at an interactive terminal.</param>
/// <param name="Actor">The envelope's actor: 'human:cli', 'session:mcp', 'service:host' and the like.</param>
/// <param name="CommandId">This attempt's id; for a service caller, the run's (each command attempt under it gets its
/// own).</param>
/// <param name="CorrelationId">The correlation every event of this call carries.</param>
/// <param name="Repo">The repo a session caller is scoped to (X-Sindri-Repo), or null.</param>
/// <param name="Launch">The launch of the session Sindri itself started (X-Sindri-Launch), or null for an owner-started session, a human or a service.</param>
public sealed record CallerContext(CallerClass Class, bool Terminal, string Actor, Guid Guid, Guid Guid, RepoName? Repo, LaunchId? Launch = null)
{
    public DeviceId? RemoteDevice { get; init; }
    public bool IsMate { get; init; }
    public bool HoldsHomeToken { get; init; }

    /// <inheritdoc />
    public override string ToString() => "CallerContext(hidden)";
}
