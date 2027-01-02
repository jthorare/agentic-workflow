using Aw.Kernel;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Features.Boards;

/// <summary>A kept message that no terminal gets: it was a session's first one, or it has no text.</summary>
internal static class CardWakesSent
{
    /// <summary>Marks it delivered.</summary>
    /// <param name="wakes">The queue.</param>
    /// <param name="card">The card.</param>
    /// <param name="request">The wake's id.</param>
    internal static async ValueTask<Result<Unit>> Sent(this ICardWakes wakes, BoardCardId card, string request)
    {
        // why: no cancellation: a message left waiting would be typed later
        var taken = await wakes.Next(card, request, CancellationToken.None).ConfigureAwait(false);
        if (taken.IsError || taken.Value is null)
        {
            return taken.IsError ? taken.Error : Unit.Value;
        }

        var settled = await wakes.Settle(request, proven: true, CancellationToken.None).ConfigureAwait(false);
        return settled.IsError ? settled.Error : Unit.Value;
    }
}
