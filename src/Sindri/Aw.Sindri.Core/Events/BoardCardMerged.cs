using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Events;

/// <summary>A card's pull request merged through Sindri's own call (issue 6029).</summary>
/// <param name="Card">The card.</param>
/// <param name="Pr">The pull request ('owner/name#42').</param>
/// <param name="Head">The head that merged.</param>
/// <param name="How">What allowed it.</param>
/// <param name="By">Who allowed it.</param>
/// <param name="At">When.</param>
/// <param name="WithoutReview">Whether no finished review covered the head.</param>
public sealed record BoardCardMerged(BoardCardId Card, string Pr, string Head, MergeAllowance How, string By, DateTimeOffset At, bool WithoutReview);
