using Aw.Kernel;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Workflow;
using Aw.Sindri.Core.Workflow.Engine.Runtime;

namespace Aw.Sindri.Infrastructure.Workflows.Activities;

/// <summary>
/// The instance reader with no instance behind it. The recipe workflow is gone, so every read answers 'not found'. The idle-session sweep, the stalled-run
/// read and the launch picks still ask it about launches the ledger kept from before.
/// </summary>
internal sealed class NoInstances : IInstanceReader
{
    public ValueTask<Result<InstanceView>> Get(InstanceAddress address, CancellationToken cancellationToken) =>
        ValueTask.FromResult<Result<InstanceView>>(WorkflowErrors.InstanceNotFound.With($"no instance {address.Value}: workflow instances are gone"));
}
