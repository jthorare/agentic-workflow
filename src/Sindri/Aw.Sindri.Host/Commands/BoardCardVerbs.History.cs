using Aw.Sindri.Contracts.Boards.Http;

namespace Aw.Sindri.Host.Commands;

internal sealed partial class BoardCardVerbs
{
    internal static string Words(BoardCardHistoryRow line) => line.Change switch
    {
        BoardCardChange.ProofRecorded => "proof recorded",
        BoardCardChange.ProofPolicySet => "proof policy" + Opt(": ", line.Reason),
        BoardCardChange.ProofBaselineAccepted => "new picture accepted" + Opt(": ", line.Reason),
        BoardCardChange.Added => $"added in {line.Column}: {line.Title}",
        BoardCardChange.Updated when line.Reason is { } said => said,
        BoardCardChange.Updated => $"title or key changed: {line.Title}{Opt(" ", line.IssueKey)}",
        BoardCardChange.Linked => $"linked {line.Target}{Opt(" from ", line.From)}",
        BoardCardChange.Primary => $"primary PR {Opt(string.Empty, PrimaryTarget(line.Target))}"
            + Opt(line.Target is null ? "taken away, was " : ", replaced ", line.Replaced),
        BoardCardChange.LinkConflict => $"link refused: {line.Target} is held by the card {line.HeldBy?.Value}",
        BoardCardChange.Reopened => $"reopened in {line.Column}: {line.Reason}",
        BoardCardChange.Moved => $"moved to {line.Column}{Opt(" by ", line.From)}",
        BoardCardChange.HandsOff => "hands-off " + line.HandsOff + Opt("; ", line.Reason),
        BoardCardChange.Removed => "removed from the board",
        BoardCardChange.Restored => "restored" + Opt("; ", line.Reason),
        BoardCardChange.AutoMove => line.Reason ?? string.Empty,
        _ => throw new ArgumentOutOfRangeException(nameof(line), line.Change, "not a card change"),
    };
}
