namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>What the command palette asks a card (<see cref="BoardCardViewModel"/>, continued; issue 6088).</summary>
internal sealed partial class BoardCardViewModel
{
    /// <summary>"step 3 of 6" while the card's status counts steps, or null.</summary>
    internal string? StepWords => _status is { Step: { } step, Steps: { } steps } ? Labels.PaletteStep(step, steps) : null;

    /// <summary>Its pull request's tests as served ("pass", "fail", "running"), or null.</summary>
    internal string? Checks => _pr?.Ci;

    /// <summary>True while an agent is starting or at work on the card; an idle linked session is not enough.</summary>
    internal bool IsWorking => IsStarting || IsAtWork;

    /// <summary>True when the session is one of the card's: a linked one, its run's or its rail's.</summary>
    /// <param name="session">The session's ref.</param>
    /// <returns>True when the card holds it.</returns>
    internal bool HasSession(string session) =>
        session.Length > 0
        && (_sessions.Contains(session, StringComparer.Ordinal)
            || string.Equals(LatestRunLaunchSession, session, StringComparison.Ordinal)
            || string.Equals(RailSession, session, StringComparison.Ordinal));
}
