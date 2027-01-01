using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Kernel.Services;

namespace Aw.Sindri.Features.Boards;

/// <summary>Says that many agents ended together (issue 7063).</summary>
[AwQuery]
internal sealed class GetEndedAgentsService(EndedAgentCards cards) : IService<GetEndedAgentsRequest, GetEndedAgentsResponse>
{
    public async ValueTask<Result<GetEndedAgentsResponse>> Handle(GetEndedAgentsRequest request, CancellationToken cancellationToken)
    {
        var read = await cards.Read(cancellationToken).ConfigureAwait(false);
        if (read.IsError)
        {
            return read.Error;
        }

        return read.Value is [var newest, ..]
            ? new GetEndedAgentsResponse(newest.Ended.Launches.Count, newest.Ended.At, newest.Ended.Closed, newest.Cards)
            {
                Coming = newest.Count(EndedAgentState.Coming),
                Back = newest.Count(EndedAgentState.Back),
                Failed = newest.Failed,
                Staying = newest.Staying,
            }
            : new GetEndedAgentsResponse(0, At: null, TerminalsClosed: false, []);
    }
}
