using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// Why the card's last start or resume failed, on a seat where nothing runs and a wake still works: a refusal with the route 'wake'. It comes from the launch's
/// row, so it outlives a restart and goes with the next start that works.
/// </summary>
internal static class CardStartFailure
{
    /// <summary><paramref name="seat"/>, with the reason where the card's newest launch failed.</summary>
    internal static async ValueTask<Result<CardAgentSeat>> Tell(IViewReader views, BoardCardDetail card, CardAgentSeat seat, CancellationToken cancellationToken)
    {
        if (seat is not { Route: "wake", State: "none" or "ended", Refusal: null })
        {
            return seat;
        }

        var listed = await views.List<LaunchRow>(ViewNames.Launches, cancellationToken).ConfigureAwait(false);
        if (listed.IsError)
        {
            return listed.Error;
        }

        var last = CardSessionLinks.Follow(listed.Value, CardSessionLinks.Of(card)).Where(static l => l.Mode != LaunchMode.Attach).MaxBy(static l => l.Sequence);

        // why: a conversation that can't go on is no failed start; the seat says that the conversation is lost
        return last is { State: LaunchState.Failed } && !string.Equals(last.Code, SindriErrors.LaunchNoSession.Code, StringComparison.Ordinal)
            ? seat with { Refusal = new CardSeatRefusal(last.Code ?? SindriErrors.LaunchTimedOut.Code, Detail(last), Fix(seat)) }
            : seat;
    }

    // why: the row's own message names commands and limits; the card says what happened in plain words
    private static string Detail(LaunchRow failed) =>
        failed.Message?.Contains("within", StringComparison.Ordinal) == true ? "The agent didn't start in time." : "The agent didn't start.";

    private static string Fix(CardAgentSeat seat)
    {
        var press = seat.Resumable && string.Equals(seat.State, "ended", StringComparison.Ordinal) ? "Press Resume to try again." : "Press Start to try again.";
        return seat.Waiting is { Count: > 0 } ? "Your message is kept. " + press : press;
    }
}
