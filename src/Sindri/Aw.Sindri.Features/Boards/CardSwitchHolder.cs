using Aw.Sindri.Core.Launches;

namespace Aw.Sindri.Features.Boards;

/// <summary>Who holds the card, as a switch sees it (issue 5696).</summary>
/// <param name="Starting">The card's own agent is asked for and not up yet.</param>
/// <param name="Old">The card's own agent, alive or ended; null when it has none, or a run of the card is open.</param>
/// <param name="Beside">Another agent of the card that runs too.</param>
internal sealed record CardSwitchHolder(bool Starting, LaunchRow? Old, LaunchRow? Beside);
