using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Events;

/// <summary>A merge was asked for and the forge gave no answer, so it may or may not have merged (issue 6029).</summary>
/// <param name="Card">The card.</param>
/// <param name="Pr">The pull request ('owner/name#42').</param>
/// <param name="Head">The head asked for.</param>
/// <param name="How">What allowed it.</param>
/// <param name="By">Who asked.</param>
/// <param name="At">When.</param>
/// <param name="WithoutReview">Whether no finished review covered the head.</param>
public sealed record BoardCardMergeUnanswered(BoardCardId Card, string Pr, string Head, MergeAllowance How, string By, DateTimeOffset At, bool WithoutReview);
