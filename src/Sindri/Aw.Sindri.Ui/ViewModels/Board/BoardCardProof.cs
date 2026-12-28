using Aw.Sindri.Ui.Api.Boards;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>A card's proof as its panel shows it (issue 7049).</summary>
/// <param name="Title">The verdict, or that the check never ran.</param>
/// <param name="Reason">What the verdict rests on.</param>
/// <param name="Stale">Why it no longer speaks for the card, or an empty text.</param>
/// <param name="Commits">The two commits.</param>
/// <param name="IsFixed">True only for a "fixed" that is current: nothing else is drawn green.</param>
/// <param name="Before">The PNG of the old commit, or null.</param>
/// <param name="After">The PNG of the new commit, or null.</param>
internal sealed record BoardCardProof(string Title, string Reason, string Stale, string Commits, bool IsFixed, ReadOnlyMemory<byte>? Before = null, ReadOnlyMemory<byte>? After = null)
{
    /// <summary>A card with no check.</summary>
    internal static readonly BoardCardProof None = new(string.Empty, string.Empty, string.Empty, string.Empty, IsFixed: false);

    /// <summary>What was checked: a line per step with what it expects.</summary>
    public IReadOnlyList<string> Steps { get; init; } = [];

    /// <summary>How often the card was checked, with every other verdict; or an empty text.</summary>
    public string Tally { get; init; } = string.Empty;

    /// <summary>Who named the old commit by hand, or an empty text.</summary>
    public string OldNamed { get; init; } = string.Empty;

    /// <summary>True when there are steps to show.</summary>
    public bool HasSteps => Steps.Count > 0;

    /// <summary>True when the card was checked at least once.</summary>
    public bool HasTally => Tally.Length > 0;

    /// <summary>True when a hand named the old commit.</summary>
    public bool IsOldNamed => OldNamed.Length > 0;

    /// <summary>True when there is something to show.</summary>
    public bool IsShown => Title.Length > 0;

    /// <summary>True when the proof has a reason.</summary>
    public bool HasReason => Reason.Length > 0;

    /// <summary>True when the proof is out of date.</summary>
    public bool IsStale => Stale.Length > 0;

    /// <summary>True when there is a picture of the old commit.</summary>
    public bool HasBefore => Before is not null;

    /// <summary>True when there is a picture of the new commit.</summary>
    public bool HasAfter => After is not null;

    /// <summary>Draws an answer, without its pictures.</summary>
    /// <param name="read">The answer.</param>
    /// <returns>What the panel shows.</returns>
    internal static BoardCardProof Of(CardProofView read)
    {
        if (read.Proof is not { } proof)
        {
            return read.CheckHash is null ? None : None with { Title = Labels.ProofNotRun, Steps = Cleaned(read.Check), Tally = Labels.ProofTally(read.Tally) };
        }

        var stale = Labels.ProofAge(read.Age);
        return new BoardCardProof(Labels.ProofVerdict(proof.Verdict), BoardText.Clean(proof.Reason), stale, Labels.ProofCommits(proof.OldCommit, proof.NewCommit, proof.At), stale.Length == 0 && string.Equals(proof.Verdict, "fixed", StringComparison.Ordinal))
        {
            Steps = Cleaned(proof.Steps),
            Tally = Labels.ProofTally(read.Tally),
            OldNamed = Labels.ProofOldNamed(proof.OldNamedBy),
        };
    }

    private static List<string> Cleaned(IReadOnlyList<string> steps) => [.. steps.Select(static s => BoardText.Clean(s))];
}
