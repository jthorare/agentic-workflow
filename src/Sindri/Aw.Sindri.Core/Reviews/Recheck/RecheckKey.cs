using System.Globalization;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Reviews.Recheck;

/// <summary>
/// What one recheck reads (issue 5222, PR 14): a pull request by its repository id and number, or a board card's plan before
/// the card has a draft. Every delivery for one key joins the same generation fence, so one writer records each result.
/// </summary>
/// <param name="Value">The canonical key text (pull:4242#7, card:crd_1).</param>
public sealed record RecheckKey(string Value)
{
    /// <summary>The key of a pull request.</summary>
    /// <param name="repoId">The repository's immutable forge id.</param>
    /// <param name="number">The pull request number.</param>
    /// <returns>The key.</returns>
    public static RecheckKey Pull(long repoId, int number) => new(string.Create(CultureInfo.InvariantCulture, $"pull:{repoId}#{number}"));

    /// <summary>The key of a board card's plan run, before the card has a draft.</summary>
    /// <param name="cardId">The card's id.</param>
    /// <returns>The key.</returns>
    public static RecheckKey CardPlan(BoardCardId cardId) => new("card:" + cardId.Value);
}
