using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Chat;

/// <summary>One kept message of yours.</summary>
/// <param name="Id">The id it is sent under; null for one that was refused.</param>
/// <param name="Text">The text.</param>
/// <param name="Tried">When it was sent first.</param>
/// <param name="Mark">What became of it, or null while it was on its way.</param>
/// <param name="CanRetry">Whether a tap sends it again.</param>
/// <param name="GivenUp">Whether the computer once couldn't tell whether it arrived, so it may be taken away.</param>
/// <param name="After">The place of the last message the transcript held at the first try; null when an older app kept it.</param>
/// <param name="Card">For a card's reply box, the send that isn't settled. A chat has none.</param>
internal sealed record KeptMessage(string? Id, string Text, DateTimeOffset Tried, string? Mark, bool CanRetry, bool GivenUp = false, long? After = null, KeptCardTry? Card = null);
