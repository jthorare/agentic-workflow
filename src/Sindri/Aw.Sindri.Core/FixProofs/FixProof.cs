using System.Text.Json.Serialization;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.FixProofs;

/// <summary>What Sindri found when it ran a card's check on two commits. It belongs to that check and to the new commit, and is never changed.</summary>
/// <param name="Card">The card.</param>
/// <param name="CheckHash">The hash of the check that ran.</param>
/// <param name="OldCommit">The commit before the repair.</param>
/// <param name="NewCommit">The commit with the repair.</param>
/// <param name="At">When Sindri looked up the two commits, before the first run.</param>
/// <param name="Verdict">The verdict.</param>
/// <param name="Reason">What it rests on.</param>
/// <param name="Runs">Every run, the old commit first.</param>
/// <param name="Pictures">The commits a picture was kept of.</param>
public sealed record FixProof(BoardCardId Card, string CheckHash, string OldCommit, string NewCommit, DateTimeOffset At, ProofVerdict Verdict, string Reason, IReadOnlyList<ProofRun> Runs, IReadOnlyList<ProofSide> Pictures)
{
    /// <summary>The check that ran, in plain words: a line per step with what it expects.</summary>
    public IReadOnlyList<string> Steps { get; init; } = [];

    /// <summary>Who named the old commit by hand, or null when Sindri took the one the repair branched from.</summary>
    public string? OldNamedBy { get; init; }

    /// <summary>Older rows are checks.</summary>
    public ProofKind Kind { get; init; } = ProofKind.FixCheck;

    /// <summary>SHA-256 of the staged verification pack.</summary>
    public string? PackDigest { get; init; }

    /// <summary>The Sindri runner that collected this evidence.</summary>
    public string? Provenance { get; init; }

    /// <summary>At most eight comparisons.</summary>
    public IReadOnlyList<ProofOutcome> Outcomes { get; init; } = [];

    /// <summary>The screens the command looked at; null for a proof without any.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<ProofVisualBaselineSummary>? VisualBaselines { get; init; }

    /// <summary>The comparison that needs a person's judgment.</summary>
    public ProofOutcomeKind? PendingSubjectiveKind { get; init; }

    /// <summary>Who approved the subjective evidence.</summary>
    public string? SubjectiveApprovedBy { get; init; }

    /// <summary>When the person approved it.</summary>
    public DateTimeOffset? SubjectiveApprovedAt { get; init; }

    /// <summary>Whether a picture of this proof is gone from disk: old screenshots are deleted, the comparisons stay. Set when the newest proof is read, and never stored.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool ArtifactPruned { get; init; }

    /// <summary>Checks a full Git object name for either repository hash format.</summary>
    /// <param name="value">The Git object name.</param>
    /// <returns>Whether it is a complete commit id.</returns>
    public static bool IsCommit(string? value) => value is { Length: 40 or 64 } && value.All(char.IsAsciiHexDigit);

    /// <summary>The check hash or the runner's pack digest.</summary>
    /// <returns>The identity of the evidence.</returns>
    public string? Digest() => Kind == ProofKind.VerificationPack ? PackDigest : CheckHash;

    /// <summary>Whether the proof still speaks for the card.</summary>
    /// <param name="checkHash">The current check hash or pack digest.</param>
    /// <param name="head">The card's commit now, or null when it can't be read.</param>
    /// <param name="terminalProven">Whether the board locked this proof at completion.</param>
    /// <returns>Why not, or <see cref="ProofAge.Current"/>.</returns>
    public ProofAge AgeAt(string? checkHash, string? head, bool terminalProven = false) =>
        terminalProven ? ProofAge.Current
        : checkHash is null || !string.Equals(checkHash, Digest(), StringComparison.Ordinal) ? ProofAge.CheckChanged
        : head is null ? ProofAge.CommitUnknown
        : string.Equals(head, NewCommit, StringComparison.OrdinalIgnoreCase) ? ProofAge.Current
        : ProofAge.CommitChanged;
}
