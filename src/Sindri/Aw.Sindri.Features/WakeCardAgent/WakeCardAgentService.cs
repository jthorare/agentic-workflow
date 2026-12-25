using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;

namespace Aw.Sindri.Features.WakeCardAgent;

/// <summary>Not built yet (issue 6030): every call is refused, so nothing is sent and nothing starts.</summary>
internal sealed class WakeCardAgentService : IService<WakeCardAgentRequest, WakeCardAgentResponse>
{
    public ValueTask<Result<WakeCardAgentResponse>> Handle(WakeCardAgentRequest request, CancellationToken cancellationToken) =>
        ValueTask.FromResult<Result<WakeCardAgentResponse>>(SindriErrors.WakeNotBuilt.With("Waking a card's agent is not built yet; nothing was sent or started (fix: use 'sindri board card reply' for a live agent)"));
}
