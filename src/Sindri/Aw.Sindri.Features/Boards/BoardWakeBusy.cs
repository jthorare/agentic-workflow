namespace Aw.Sindri.Features.Boards;

/// <summary>Why the runs say that nobody is woken for a red pull request now (issue 5979).</summary>
/// <param name="Reason">The reason, for the run page.</param>
/// <param name="AskAgain">True when the commit still needs somebody once this is over; false when someone works on the checks already.</param>
internal sealed record BoardWakeBusy(string Reason, bool AskAgain);
