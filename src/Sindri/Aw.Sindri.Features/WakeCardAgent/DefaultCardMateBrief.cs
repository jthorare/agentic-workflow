using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Instructions;

namespace Aw.Sindri.Features.WakeCardAgent;

/// <summary>The plain brief until the work team's own: the Mate reads the card and its pull request and may change, push and open a pull request in its worktree. The card's title stays out of the instructions, since it is untrusted text.</summary>
internal sealed class DefaultCardMateBrief(IBoardCards cards, IStandingInstructions? standing = null) : ICardMateBrief
{
    private static readonly string[] _tools = ["board_card_get"];

    public async ValueTask<Result<CardMateBrief>> For(BoardCardId card, CardWakeCause cause, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(cause);
        var read = await cards.Get(card, cancellationToken).ConfigureAwait(false);
        if (read.IsError)
        {
            return read.Error;
        }

        if (read.Value is not { } found)
        {
            return SindriErrors.CardNotFound.With($"No card {card.Value}");
        }

        var texts = standing is null ? Results.Success(StandingTexts.None) : await standing.Read(found.Card.Board, cancellationToken).ConfigureAwait(false);
        if (texts.IsError)
        {
            return texts.Error;
        }

        return new CardMateBrief(
            texts.Value.Appended($"You are the agent of board card {card.Value}. Read the card with board_card_get, and its pull request if it has one. Work in this worktree: you may edit, commit, push and open a pull request. If the repository has a pull request template, fill it in, every heading. Push your branch under its own name. Never remove this card."),
            cause.Text, _tools, Worktree: null, AllowPush: true, Provider: null, Model: null);
    }
}
