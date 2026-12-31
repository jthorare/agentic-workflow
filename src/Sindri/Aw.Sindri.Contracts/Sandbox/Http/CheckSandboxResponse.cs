using Aw.Sindri.Contracts.Ids;
using Aw.Sindri.Contracts.Workflows.Http;

namespace Aw.Sindri.Contracts.Sandbox.Http;

/// <summary>What the checks found, in the owner's words.</summary>
/// <param name="Blockers">Every blocker, each as the sentence the card and doctor say; none when a Step can be confined.</param>
/// <param name="ReadyToResume">The parked instances the next press would resume, oldest first; empty while a blocker stands.</param>
/// <param name="Ready">True when nothing blocks a Step.</param>
public sealed record CheckSandboxResponse(IReadOnlyList<SandboxBlockerLine> Blockers, IReadOnlyList<WorkflowInstanceId> ReadyToResume, bool Ready)
{
    /// <summary>When the checks ran; left out when the answer was not recorded.</summary>
    public DateTimeOffset? CheckedAt { get; init; }
    /// <summary>The Steps a resume would start, as ‘ReadyToResume’ orders and caps them, each with its item and title.</summary>
    public IReadOnlyList<SandboxResumeLine> Resume { get; init; } = [];
    /// <summary>The checks that were skipped, each as a sentence; always present, empty when every check ran. Informational: it changes neither ‘Ready’ nor ‘Blockers’.</summary>
    public IReadOnlyList<string> NotChecked { get; init; } = [];
}
