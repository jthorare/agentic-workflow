using Aw.Kernel;
using Aw.Kernel.Services;

namespace Aw.Sindri.Features.Mate;

/// <summary>Sends a card agent's question to the home Mate once and waits for its answer (issue 6109).</summary>
internal sealed class AskMateService : IService<AskMateRequest, MateAskView>
{
    public ValueTask<Result<MateAskView>> Handle(AskMateRequest request, CancellationToken cancellationToken) => throw new NotSupportedException();
}
