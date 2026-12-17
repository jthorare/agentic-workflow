using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Features.Boards;

/// <summary>What the card slices share (issue 5247): who may write a card, the id a request names and the answer of a write.</summary>
internal static class BoardCardCalls
{
    /// <summary>The caller of a card write.</summary>
    /// <param name="callers">The caller.</param>
    /// <param name="action">The write, for the message.</param>
    /// <returns>The caller; SND-AUTH-002 for none and for an agent session (a card write is the owner's; code in this process calls <see cref="IBoardCards"/>).</returns>
    public static Result<CallerContext> Owner(ICallerContextAccessor callers, string action) => callers.Current switch
    {
        null => SindriErrors.AuthRefused.With(action + " needs a caller"),
        { Class: CallerClass.Session } => SindriErrors.AuthRefused.With(action + " is the owner's: an agent session may read a card (sindri board card show <card>) and not write one"),
        { } caller => caller,
    };

    /// <summary>The card a request names.</summary>
    /// <param name="typed">The id as sent.</param>
    /// <returns>The id, or SND-API-INVALID.</returns>
    public static Result<BoardCardId> Card(string? typed) =>
        BoardCardId.TryFrom(typed?.Trim() ?? string.Empty, out var id) ? id : SindriErrors.InvalidInput.With("that is not a card id (sindri board show <board> --json lists a board's cards)");

    /// <summary>The answer of a write.</summary>
    /// <param name="caller">The caller.</param>
    /// <param name="written">What the writer did.</param>
    /// <returns>The response, or the writer's error.</returns>
    public static Result<BoardCardResponse> Answer(CallerContext caller, Result<BoardCardWritten> written) =>
        written.IsError ? written.Error : new BoardCardResponse(new CommandAccepted(caller.CommandId, written.Value.Sequence ?? 0), written.Value.Card, written.Value.Changed);
}
