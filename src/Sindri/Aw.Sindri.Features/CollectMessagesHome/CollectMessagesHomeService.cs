using Aw.Kernel;
using Aw.Kernel.Services;

namespace Aw.Sindri.Features.CollectMessagesHome;

/// <summary>A stub until M1i is built (messages spec §14).</summary>
internal sealed class CollectMessagesHomeService : IService<CollectMessagesHomeRequest, CollectMessagesHomeResponse>
{
    public ValueTask<Result<CollectMessagesHomeResponse>> Handle(CollectMessagesHomeRequest request, CancellationToken cancellationToken) =>
        throw new NotSupportedException("CollectMessagesHome is not built yet: messages spec §14 phase M1i");
}
