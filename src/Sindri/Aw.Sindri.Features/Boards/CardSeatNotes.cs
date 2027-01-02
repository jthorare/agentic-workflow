using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Text;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>Why a message on a card waits, for the card's seat.</summary>
[AwService(AwServiceLifetime.Scoped)]
internal sealed class CardSeatNotes(CardAgentResume resume, ITextScrubber scrubber, CardResumeGate? gate = null, CardWakeTurns? turns = null)
{
    /// <summary>Why the card takes no message while an earlier one is uncertain, or null.</summary>
    internal CardSeatRefusal? Held(BoardCardDetail card, IReadOnlyList<CardWake> open) => CardWakeSentences.Held(card.Card.Id, open, turns);

    /// <summary>What a message to a resumed agent without an input box says, or null.</summary>
    internal string? NotReady(string? live) => live is not null && turns?.Unready(LaunchId.From(live)) == true ? CardWakeSentences.NotReady : null;

    internal ValueTask<Result<CardAgentSeat>> Failure(IBoardViewReader views, BoardCardDetail card, CardAgentSeat seat, CancellationToken cancellationToken) =>
        CardStartFailure.Tell(views, scrubber, card, seat, cancellationToken);

    // why: what holds the resume back comes first; a message written for another agent says so before 'no turn yet'
    internal static string? Note(string? why, string? trust, string? stays) =>
        string.Equals(why, CardWakeSentences.NoTurn, StringComparison.Ordinal) ? trust ?? stays ?? why : why ?? trust ?? stays;

    // why it is not typed or brought back: with an agent, that it has had no turn yet; with none, what holds the resume back
    internal async ValueTask<Result<string?>> Why(BoardCardDetail card, string? live, CancellationToken cancellationToken)
    {
        // why: the seat of an ended agent names its launch too
        var silent = live is null ? Results.Success<string?>(value: null) : await resume.Silent(live, cancellationToken).ConfigureAwait(false);
        if (silent.IsError || silent.Value is not null)
        {
            return silent;
        }

        var found = gate is null ? Results.Success<CardConversation?>(value: null) : await resume.Find(card, cancellationToken).ConfigureAwait(false);
        return found.IsError || found.Value?.Gone is not { } gone ? Unheld(found.IsError ? found.Error : null) : await Holding(gone, cancellationToken).ConfigureAwait(false);
    }

    private static Result<string?> Unheld(Error? error) => error is { } failed ? failed : Results.Success<string?>(value: null);

    /// <summary>Whether the ended agent never comes back, so the card offers Start and no Resume.</summary>
    internal async ValueTask<Result<bool>> NeverBack(LaunchRow gone, CancellationToken cancellationToken)
    {
        if (gate is null)
        {
            return false;
        }

        var permanent = await gate.Permanent(gone, cancellationToken).ConfigureAwait(false);
        return permanent.IsError ? permanent.Error : permanent.Value is { ForGood: true };
    }

    // a resume that is asked for already is held by nothing
    private async ValueTask<Result<string?>> Holding(LaunchRow gone, CancellationToken cancellationToken)
    {
        var next = await resume.Next(gone, cancellationToken).ConfigureAwait(false);
        if (next.IsError || next.Value.Asked)
        {
            return Unheld(next.IsError && !CardAgentStarts.Lost(next.Error) ? next.Error : null);
        }

        var hold = await CardResumeGate.Holds(gate, gone, pressed: false, cancellationToken).ConfigureAwait(false);
        return hold.IsError ? hold.Error : hold.Value?.Note;
    }
}
