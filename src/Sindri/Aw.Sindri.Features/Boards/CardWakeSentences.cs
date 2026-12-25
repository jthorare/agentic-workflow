using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Features.Boards;

/// <summary>What the card's queue says to a person, in one place for the reply's answer and the card's read.</summary>
internal static class CardWakeSentences
{
    internal const string Waiting = "Your message is waiting and goes in when the agent takes it.";

    /// <summary>The reply state with the card's queue in it.</summary>
    internal static CardReplyState Add(CardReplyState state, IReadOnlyList<CardWake> open) => state;
}
