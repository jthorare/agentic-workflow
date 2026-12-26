using Aw.Sindri.Ui.Terminal;

namespace Aw.Sindri.Ui.Phone.Terminal;

/// <summary>What a live stream tells as it goes.</summary>
/// <param name="Frame">Told each picture, and how many rows of older lines the computer holds above the live screen.</param>
/// <param name="Live">Told the link that drew the picture, or null when the computer takes no typing, and whether a size sent to the computer would change the session's.</param>
/// <param name="Stale">Told that the picture on screen is no longer live.</param>
/// <param name="Unanswered">Told that the computer couldn't tell in time whether the session is there, and that it will be asked again.</param>
/// <param name="Clock">Times how long the link has said nothing, and the pause before the computer is asked again.</param>
internal sealed record LiveEvents(Action<TerminalGrid, int> Frame, Action<ITerminalLink?, bool> Live, Action Stale, Action Unanswered, TimeProvider Clock);
