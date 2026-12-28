using Aw.Kernel;

namespace Aw.Sindri.Features.Boards;

/// <summary>Why a card does not bring an ended agent back by itself; the message stays until that changes or the person takes it back.</summary>
/// <param name="Error">What a start with no text answers.</param>
/// <param name="Note">What the card says.</param>
internal sealed record CardResumeHold(Error Error, string Note);
