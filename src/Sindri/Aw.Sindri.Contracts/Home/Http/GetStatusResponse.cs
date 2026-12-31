using Aw.Sindri.Contracts.Projects.Http;
using Aw.Sindri.Contracts.Sessions.Http;
using Aw.Sindri.Contracts.Setup.Http;

namespace Aw.Sindri.Contracts.Home.Http;

/// <summary>The control plane's status, as both the CLI and the UI show it.</summary>
/// <param name="Running">Whether this process holds the host lease.</param>
/// <param name="Pid">Its process id.</param>
/// <param name="Epoch">The lease epoch it holds (0 when none).</param>
/// <param name="LeaseExpiresAt">When the grant lapses without a renewal.</param>
/// <param name="Profile">The approved and live profile.</param>
/// <param name="Services">Each scheduled service with its cadence and last run.</param>
public sealed record GetStatusResponse(
    bool Running,
    int Pid,
    long Epoch,
    DateTimeOffset? LeaseExpiresAt,
    ProfileStatus Profile,
    IReadOnlyList<ServiceStatus> Services)
{
    public int ApiVersion { get; init; }
    public ViewsStatus? Views { get; init; }
    public HealthReport? Health { get; init; }
    public SessionStatus? Sessions { get; init; }
    public SelfHealDraftsStatus? SelfHeal { get; init; }
}
