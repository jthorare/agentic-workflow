namespace Aw.Sindri.Core.Boards;

/// <summary>What a card's Mate may do, as one table (W9). It states the rights; the server does not enforce them yet, and no card's Mate is started with them.</summary>
public static class CardMateRights
{
    /// <summary>The verdict for one action. An action this table does not know is never allowed.</summary>
    /// <param name="action">The action.</param>
    /// <returns>The verdict.</returns>
    public static CardMateVerdict For(CardMateAction action) => action switch
    {
        CardMateAction.ReadCard => CardMateVerdict.Alone,
        CardMateAction.PushToOwnBranch => CardMateVerdict.Alone,
        CardMateAction.AnswerOwnThreads => CardMateVerdict.Alone,
        CardMateAction.RunStepAgain => CardMateVerdict.Alone,
        CardMateAction.MoveOwnCard => CardMateVerdict.Alone,
        CardMateAction.UpdatePullText => CardMateVerdict.Alone,
        CardMateAction.Merge => CardMateVerdict.Asks,
        CardMateAction.Deploy => CardMateVerdict.Asks,
        CardMateAction.DeleteOrClose => CardMateVerdict.Asks,
        CardMateAction.ExceedBudget => CardMateVerdict.Asks,
        CardMateAction.WriteToPeople => CardMateVerdict.Asks,
        CardMateAction.ChangeOwnRights => CardMateVerdict.Never,
        CardMateAction.TouchOtherCard => CardMateVerdict.Never,
        CardMateAction.AnswerWithoutOwnerWords => CardMateVerdict.Never,
        CardMateAction.SwitchHandsOff => CardMateVerdict.Never,
        _ => CardMateVerdict.Never,
    };
}
