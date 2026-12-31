using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Kernel.Services;

namespace Aw.Sindri.Features.Mate;

/// <summary>Returns open card-agent questions waiting on the home Mate, newest first, for the owner (at this computer or a paired device) or the Mate.</summary>
[AwQuery]
internal sealed class ListMateAsksService(MateAskGate gate, MateAskRights rights) : IService<ListMateAsksRequest, MateAskView[]>
{
    public ValueTask<Result<MateAskView[]>> Handle(ListMateAsksRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var caller = rights.CanList();
        return ValueTask.FromResult<Result<MateAskView[]>>(caller.IsError ? caller.Error : gate.ListOpen());
    }
}
