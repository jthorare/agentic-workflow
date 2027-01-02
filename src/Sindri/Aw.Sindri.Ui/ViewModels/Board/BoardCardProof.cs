using Aw.Sindri.Contracts.Boards;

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

    /// <summary>A card whose proof is on its way.</summary>
    internal static readonly BoardCardProof Reading = None with { IsLoading = true };

    /// <summary>A card whose proof could not be read.</summary>
    /// <param name="why">The sentence of the failure.</param>
    /// <returns>What the panel shows, with its Try again button.</returns>
    internal static BoardCardProof Unread(string why) => None with { LoadErrorText = why };

    /// <summary>True until the first answer.</summary>
    public bool IsLoading { get; init; }

    /// <summary>Why the proof could not be read, or empty.</summary>
    public string LoadErrorText { get; init; } = string.Empty;

    /// <summary>True when the proof could not be read.</summary>
    public bool HasLoadError => LoadErrorText.Length > 0;

    /// <summary>The comparisons, the main one first.</summary>
    public IReadOnlyList<BoardProofOutcome> Outcomes { get; init; } = [];

    /// <summary>True when there are comparisons.</summary>
    public bool HasOutcomes => Outcomes.Count > 0;

    /// <summary>The main comparison in one sentence, or empty.</summary>
    public string PrimaryHeadline => HasOutcomes ? Outcomes[0].Headline : string.Empty;

    /// <summary>The name of the old commit's picture, with its commit.</summary>
    public string BeforeName { get; init; } = Labels.ProofBefore;

    /// <summary>The name of the new commit's picture, with its commit.</summary>
    public string AfterName { get; init; } = Labels.ProofAfter;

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
    public bool IsShown => Title.Length > 0 || IsLoading || HasLoadError;

    /// <summary>True when an answer is shown.</summary>
    public bool HasVerdict => Title.Length > 0;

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
        var title = Verdict(proof, stale.Length > 0);
        var holds = string.Equals(read.Status, "proven", StringComparison.Ordinal) && !AwaitsSignOff(proof);
        return new BoardCardProof(title, BoardText.Clean(proof.Reason), stale, Labels.ProofCommits(proof.OldCommit, proof.NewCommit, proof.At), holds)
        {
            Steps = Cleaned(proof.Steps),
            Outcomes = BoardProofOutcome.Of(proof, read.Evidence),
            BeforeName = Labels.ProofPictureName(Labels.ProofBefore, proof.OldCommit),
            AfterName = Labels.ProofPictureName(Labels.ProofAfter, proof.NewCommit),
            Tally = Labels.ProofTally(read.Tally),
            OldNamed = Labels.ProofOldNamed(proof.OldNamedBy),
        };
    }

    // a pack of outcomes has no repair to call "fixed": it uses the words of the card's badge
    private static string Verdict(FixProofView proof, bool stale) =>
        proof.Outcomes.Count == 0 ? Labels.ProofVerdict(proof.Verdict)
        : !string.Equals(proof.Verdict, "fixed", StringComparison.Ordinal) ? Labels.OutcomeFailed
        : stale ? Labels.OutcomeStale
        : AwaitsSignOff(proof) ? Labels.OutcomeSignOff
        : Labels.OutcomeProven;

    private static bool AwaitsSignOff(FixProofView proof) => proof.PendingSubjectiveKind is not null && proof.SubjectiveApprovedBy is null;

    private static List<string> Cleaned(IReadOnlyList<string> steps) => [.. steps.Select(static s => BoardText.Clean(s))];
}
