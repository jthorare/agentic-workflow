using Aw.Sindri.Contracts.Ids;
using Aw.Sindri.Contracts.Workflows.Http;

namespace Aw.Sindri.Contracts.Sandbox.Http;

/// <summary>What the checks found, in the owner's words.</summary>
/// <param name="Blockers">Every blocker, each as the sentence the card and doctor say; none when a Step can be confined.</param>
/// <param name="ReadyToResume">The parked instances the next press would resume, oldest first; empty while a blocker stands.</param>
/// <param name="Ready">True when nothing blocks a Step.</param>
public sealed record CheckSandboxResponse(IReadOnlyList<SandboxBlockerLine> Blockers, IReadOnlyList<WorkflowInstanceId> ReadyToResume, bool Ready)
{
    public DateTimeOffset? CheckedAt { get; init; }
    public IReadOnlyList<SandboxResumeLine> Resume { get; init; } = [];
    public IReadOnlyList<string> NotChecked { get; init; } = [];
}
