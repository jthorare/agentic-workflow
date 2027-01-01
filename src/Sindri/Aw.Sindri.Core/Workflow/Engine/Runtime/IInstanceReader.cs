using Aw.Kernel;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Core.Workflow.Engine.Runtime;

/// <summary>
/// Reads one workflow instance (port; ARCH-CQRS-002). The recipe engine is gone, so the one adapter finds none. A read changes nothing.
/// </summary>
public interface IInstanceReader
{
    /// <summary>The 'GetInstance' Query.</summary>
    /// <param name="address">The instance.</param>
    /// <param name="cancellationToken">Cancels the query.</param>
    /// <returns>The instance, or SND-WF-001.</returns>
    public ValueTask<Result<InstanceView>> Get(InstanceAddress address, CancellationToken cancellationToken);
}
