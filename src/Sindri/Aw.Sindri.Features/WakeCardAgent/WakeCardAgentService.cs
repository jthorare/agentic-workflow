using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;

namespace Aw.Sindri.Features.WakeCardAgent;

/// <summary>
/// Reaches the agent that runs for a card (issue 6030; docs/teams/linux/seams.md section 1), under the card's lock: the same request id answers the same
/// and sends nothing, and a message is kept before it is typed. What comes later answers SND-WAKE-099: a card with no running agent, 'now' and
/// 'interrupt', the card of a pull request.
/// </summary>
internal sealed class WakeCardAgentService(IBoardCards cards, ICardAutomationGate gate, ICardWakes wakes, WakeRights rights, WakeLiveAgent live)
    : IService<WakeCardAgentRequest, WakeCardAgentResponse>
{
    // red: the parts are there and the call still refuses
    public ValueTask<Result<WakeCardAgentResponse>> Handle(WakeCardAgentRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        _ = (cards, gate, wakes, rights, live);
        return ValueTask.FromResult<Result<WakeCardAgentResponse>>(SindriErrors.WakeNotBuilt.With("Waking a card's agent is not built yet; nothing was sent or started"));
    }
}
