using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Linear;
using Aw.Sindri.Core.Profile;

namespace Aw.Sindri.Features.PollConnections;

/// <summary>Runtime dependencies for <see cref="OnCallTriageIntake"/> (grouped to stay inside AW1007's constructor limit).</summary>
internal sealed record OnCallIntakeRuntime(
    IApprovedProfile Profiles,
    ILinearTriageStore Store,
    IWorkflowStore Workflows,
    IGraphRunStarter Starter,
    TimeProvider Clock,
    OnCallEscalator? Escalator = null);
