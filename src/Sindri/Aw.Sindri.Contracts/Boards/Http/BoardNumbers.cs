namespace Aw.Sindri.Contracts.Boards.Http;

/// <summary>The numbers of one board over a period ('sindri board numbers', docs/teams/work/prs/pr-15.md). Null means not measured, never zero.</summary>
/// <param name="Cards">The cards of the board that something happened to.</param>
/// <param name="Finished">Cards that entered the finished column and have a merged pull request.</param>
/// <param name="Rescues">The cards a person rescued.</param>
/// <param name="ContinuedBySindri">Lost runs Sindri continued by itself; null while nothing records it.</param>
/// <param name="WaitForPerson">How long questions were open.</param>
/// <param name="WaitForMachine">How long steps waited for a launch slot.</param>
/// <param name="Repeats">Steps that ran more than once.</param>
public sealed record BoardNumbers(
    int Cards,
    int Finished,
    BoardRescues Rescues,
    int? ContinuedBySindri,
    BoardWait WaitForPerson,
    BoardWait WaitForMachine,
    BoardRepeats Repeats)
{
    /// <summary>Ledger-only proof counts for this period.</summary>
    public BoardProofNumbers? Proofs { get; init; }
}
