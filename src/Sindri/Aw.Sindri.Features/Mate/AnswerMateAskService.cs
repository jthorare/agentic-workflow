using Aw.Kernel;
using Aw.Kernel.Services;

namespace Aw.Sindri.Features.Mate;

/// <summary>Records the home Mate's or owner's answer to a card agent's question (issue 6109).</summary>
internal sealed class AnswerMateAskService : IService<AnswerMateAskRequest, MateAskView>
{
    public ValueTask<Result<MateAskView>> Handle(AnswerMateAskRequest request, CancellationToken cancellationToken) => throw new NotSupportedException();
}
