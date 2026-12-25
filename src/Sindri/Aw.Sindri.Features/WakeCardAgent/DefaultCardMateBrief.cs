using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Features.WakeCardAgent;

/// <summary>The plain brief until the work team's own: the Mate reads the card and its pull request and writes nothing. The card's title stays out of the instructions, since it is untrusted text.</summary>
internal sealed class DefaultCardMateBrief(IBoardCards cards) : ICardMateBrief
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

        return read.Value is null
            ? SindriErrors.CardNotFound.With($"No card {card.Value}")
            : new CardMateBrief(
                $"You are the agent of board card {card.Value}. Read the card with board_card_get, and its pull request. Write nothing: no file change, commit, push or comment.",
                cause.Text, _tools, Worktree: null, AllowPush: false, Provider: null, Model: null);
    }
}
