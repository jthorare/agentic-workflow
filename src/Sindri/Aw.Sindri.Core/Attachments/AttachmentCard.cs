using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Attachments;

/// <summary>Which card's files a launch may use. The answer comes only from what Sindri itself wrote on a run, never from what a caller sent.</summary>
public static class AttachmentCard
{
    /// <summary>The card of the launch's run, else of the run that began its conversation.</summary>
    /// <param name="trigger">The launch's run trigger, or null.</param>
    /// <param name="beganTrigger">The trigger of the run that began the conversation, or null.</param>
    /// <returns>The card, or null; the caller still checks that it exists.</returns>
    public static BoardCardId? Of(string? trigger, string? beganTrigger) =>
        (CardBoundRun.StampedCardOf(trigger) ?? CardBoundRun.StampedCardOf(beganTrigger)) is { } card && AttachmentFolder.IsCard(card) ? card : null;
}
