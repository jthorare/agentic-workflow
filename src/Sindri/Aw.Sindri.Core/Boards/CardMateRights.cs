namespace Aw.Sindri.Core.Boards;

/// <summary>What a card's Mate may do, as one table (W9). It states the rights; the server does not enforce them yet, and no card's Mate is started with them.</summary>
public static class CardMateRights
{
    private static readonly CardMateAction[] _alone =
        [CardMateAction.ReadCard, CardMateAction.PushToOwnBranch, CardMateAction.AnswerOwnThreads, CardMateAction.RunStepAgain, CardMateAction.MoveOwnCard, CardMateAction.UpdatePullText];

    private static readonly CardMateAction[] _asks =
        [CardMateAction.Merge, CardMateAction.Deploy, CardMateAction.DeleteOrClose, CardMateAction.ExceedBudget, CardMateAction.WriteToPeople];

    /// <summary>The verdict for one action. An action in neither list, a new one too, is never allowed.</summary>
    /// <param name="action">The action.</param>
    /// <returns>The verdict.</returns>
    public static CardMateVerdict For(CardMateAction action)
    {
        if (_alone.Contains(action))
        {
            return CardMateVerdict.Alone;
        }

        return _asks.Contains(action) ? CardMateVerdict.Asks : CardMateVerdict.Never;
    }
}
