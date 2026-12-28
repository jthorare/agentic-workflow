using Aw.Kernel;
using Aw.Kernel.Services;

namespace Aw.Sindri.Features.GetEndedSessionMessage;

internal sealed class GetEndedSessionMessageService : IService<GetEndedSessionMessageRequest, GetEndedSessionMessageResponse>
{
    public ValueTask<Result<GetEndedSessionMessageResponse>> Handle(GetEndedSessionMessageRequest request, CancellationToken cancellationToken) => throw new NotSupportedException();
}
