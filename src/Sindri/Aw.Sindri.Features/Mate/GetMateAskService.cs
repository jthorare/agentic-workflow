using Aw.Kernel;
using Aw.Kernel.Services;

namespace Aw.Sindri.Features.Mate;

/// <summary>Reads one card-agent question to the home Mate (issue 6109).</summary>
internal sealed class GetMateAskService : IService<GetMateAskRequest, MateAskView>
{
    public ValueTask<Result<MateAskView>> Handle(GetMateAskRequest request, CancellationToken cancellationToken) => throw new NotSupportedException();
}
