using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Messages;

namespace Aw.Sindri.Features.MarkAllRead;

/// <summary>A stub until M1h (messages spec §14): Mark all read and its Undo.</summary>
internal sealed class MarkAllReadService(IMessagesStore store) : IService<MarkAllReadRequest, MarkAllReadResponse>
{
    private readonly IMessagesStore _store = store;

    public ValueTask<Result<MarkAllReadResponse>> Handle(MarkAllReadRequest request, CancellationToken cancellationToken) =>
        throw new NotSupportedException($"MarkAllRead over {_store.GetType().Name} is not built yet: messages spec §14 phase M1h");
}
