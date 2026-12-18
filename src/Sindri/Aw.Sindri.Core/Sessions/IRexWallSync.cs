using Aw.Kernel;

namespace Aw.Sindri.Core.Sessions;

/// <summary>Port for direct horizontal Rex Wall sync over the <c lang="text">rex</c> CLI (boards spec PR 12, D9/D12).</summary>
public interface IRexWallSync
{
    /// <summary>Creates or rebuilds the board's horizontal Rex Wall session and reports any separate external Rex blocks.</summary>
    /// <param name="plan">The validated sync plan.</param>
    /// <param name="cancellationToken">Cancels the sync.</param>
    /// <returns>The sync outcome (with optional partial-sync <c lang="text">SND-BOARD-006</c> warning) or an error (<c lang="text">SND-BOARD-005</c>, <c lang="text">SND-API-INVALID</c>).</returns>
    public ValueTask<Result<RexWallSyncOutcome>> Sync(RexWallSyncPlan plan, CancellationToken cancellationToken);
}
