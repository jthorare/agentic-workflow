using Aw.Context.Core.Facade;
using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.LinearIssues;

/// <summary>Reads one Linear project live as the owner (#5489). Not built yet.</summary>
/// <param name="callers">The current caller.</param>
/// <param name="scopes">The owner's scope.</param>
/// <param name="engine">Context's Linear project reads and writes.</param>
internal sealed class GetLiveLinearProjectService(ICallerContextAccessor callers, LinearScopes scopes, IContextLinearProjectWrites engine) : IService<GetLiveLinearProjectRequest, LinearProjectWriteView>
{
    private readonly object[] _ports = [callers, scopes, engine];

    public ValueTask<Result<LinearProjectWriteView>> Handle(GetLiveLinearProjectRequest request, CancellationToken cancellationToken) =>
        throw new NotSupportedException($"not built yet ({_ports.Length} ports)");
}
