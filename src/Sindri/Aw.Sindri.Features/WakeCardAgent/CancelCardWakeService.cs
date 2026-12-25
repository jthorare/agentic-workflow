using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;

namespace Aw.Sindri.Features.WakeCardAgent;

/// <summary>Not built yet (issue 6030): no message can wait, so none is taken back.</summary>
internal sealed class CancelCardWakeService : IService<CancelCardWakeRequest, CancelCardWakeResponse>
{
    public ValueTask<Result<CancelCardWakeResponse>> Handle(CancelCardWakeRequest request, CancellationToken cancellationToken) =>
        ValueTask.FromResult<Result<CancelCardWakeResponse>>(SindriErrors.WakeNotBuilt.With("Taking a message back is not built yet; nothing changed"));
}
