using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Features.Mate;

/// <summary>Reads one card-agent question to the home Mate and its answer (issue 6109).</summary>
internal sealed class GetMateAskService(MateAskGate gate, MateAskRights rights) : IService<GetMateAskRequest, MateAskView>
{
    public async ValueTask<Result<MateAskView>> Handle(GetMateAskRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (rights.CanRead() is not { IsSuccess: true, Value: var caller } c)
        {
            return c.Error;
        }

        if (!MateMessageId.TryFrom(request.Id, out var id))
        {
            return SindriErrors.InvalidInput.With("an ask id must be a lower-case UUID version 7");
        }

        if (gate.Find(id) is not { } ask)
        {
            return SindriErrors.MateAskNotFound.With($"No question {id.Value}");
        }

        var owned = await rights.OwnsCard(caller, ask.Card, cancellationToken).ConfigureAwait(false);
        return owned.IsError ? owned.Error : ask;
    }
}
