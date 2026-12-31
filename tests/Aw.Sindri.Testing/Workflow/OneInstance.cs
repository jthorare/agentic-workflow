using Aw.Kernel;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Workflow;
using Aw.Sindri.Core.Workflow.Engine.Runtime;

namespace Aw.Sindri.Testing.Workflow;

/// <summary>One live instance, for slice tests of the reads that ask an instance for its view: any other address is SND-WF-001.</summary>
/// <param name="view">The instance it holds.</param>
public sealed class OneInstance(InstanceView view) : IInstanceReader
{
    public ValueTask<Result<InstanceView>> Get(InstanceAddress address, CancellationToken cancellationToken) =>
        ValueTask.FromResult<Result<InstanceView>>(address == view.Address ? view : WorkflowErrors.InstanceNotFound.With($"no instance {address.Value}"));
}
