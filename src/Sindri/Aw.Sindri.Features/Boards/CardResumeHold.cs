using Aw.Kernel;

namespace Aw.Sindri.Features.Boards;

/// <summary>Why a card does not bring an ended agent back by itself; the message stays until that changes or the person takes it back.</summary>
/// <param name="Error">What a start with no text answers.</param>
/// <param name="Note">What the card says.</param>
internal sealed record CardResumeHold(Error Error, string Note)
{
    /// <summary>Whether nothing can lift it: the conversation never goes on, so a person's press of Start gives the work to a new agent (issue 5696).</summary>
    internal bool ForGood { get; init; }
}
