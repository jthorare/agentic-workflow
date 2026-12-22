using Aw.Kernel;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Scheduling;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// The 'worktree-collision-radar' service (#5511 PR 4): every 30 seconds it records 'collision.detected' for two active worktrees that change the same file or the same Terraform root
/// (<see cref="WorktreeCollisionRadar"/>). Pause it with 'sindri services pause worktree-collision-radar'; a launch then falls back to the session cap alone.
/// </summary>
/// <param name="radar">One pass.</param>
internal sealed class WorktreeCollisionRadarService(WorktreeCollisionRadar radar) : IScheduledService
{
    /// <summary>What the service does, as GET /sindri/services says it.</summary>
    public const string Description = "Finds two active worktrees that change the same files or one Terraform root, and records collision.detected.";

    internal static ServiceName ServiceId { get; } = ServiceName.From("worktree-collision-radar");

    /// <summary>Runs without a profile entry, every 30 seconds.</summary>
    internal static BuiltInService BuiltIn { get; } = new(ServiceId, new Cadence(TimeSpan.FromSeconds(30)), Description);

    public ServiceName Identity() => ServiceId;

    public ValueTask<Result<ScheduledResult>> Run(ScheduledRun run, CancellationToken cancellationToken) => radar.Run(run, cancellationToken);
}
