namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>What the command palette asks a card (<see cref="BoardCardViewModel"/>, continued; issue 6088).</summary>
internal sealed partial class BoardCardViewModel
{
    /// <summary>True when the session is one of the card's.</summary>
    /// <param name="session">The session's ref.</param>
    /// <returns>True when the card holds it.</returns>
    internal bool HasSession(string session) => _sessions.Contains(session, StringComparer.Ordinal);
}
