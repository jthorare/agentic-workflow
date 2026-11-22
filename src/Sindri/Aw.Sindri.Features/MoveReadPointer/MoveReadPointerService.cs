using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Messages;

namespace Aw.Sindri.Features.MoveReadPointer;

/// <summary>A stub until M1h (messages spec §14): the local read pointer.</summary>
internal sealed class MoveReadPointerService(IMessagesStore store) : IService<MoveReadPointerRequest, MoveReadPointerResponse>
{
    private readonly IMessagesStore _store = store;

    public ValueTask<Result<MoveReadPointerResponse>> Handle(MoveReadPointerRequest request, CancellationToken cancellationToken) =>
        throw new NotSupportedException($"MoveReadPointer over {_store.GetType().Name} is not built yet: messages spec §14 phase M1h");
}
