using System.Globalization;

namespace Aw.Sindri.Ui.ViewModels;

internal static partial class Labels
{
    /// <summary>Over the picture of the old commit.</summary>
    public const string ProofBefore = "Before the repair";

    /// <summary>Over the picture of the new commit.</summary>
    public const string ProofAfter = "With the repair";

    /// <summary>The section when a check was handed in and never ran.</summary>
    internal const string ProofNotRun = "Check not run yet";

    /// <summary>The word of a verdict.</summary>
    /// <param name="verdict">The verdict's wire name.</param>
    /// <returns>The word on the card.</returns>
    internal static string ProofVerdict(string verdict) => verdict switch
    {
        "fixed" => "Fixed",
        "still-there" => "Still there",
        "never-failed" => "The check doesn't show the fault",
        "comes-and-goes" => "Comes and goes",
        _ => "Can't tell",
    };

    /// <summary>Why a proof no longer speaks for the card.</summary>
    /// <param name="age">The age's wire name.</param>
    /// <returns>The sentence, or an empty text while the proof is current.</returns>
    internal static string ProofAge(string? age) => age switch
    {
        "current" => string.Empty,
        "commit-changed" => "Out of date: the card has a newer commit",
        "check-changed" => "Out of date: the check was changed",
        _ => "The card's commit can't be read, so this may be out of date",
    };

    /// <summary>The two commits a proof compares.</summary>
    /// <param name="old">Before the repair.</param>
    /// <param name="next">With the repair.</param>
    /// <param name="at">When the last run ended.</param>
    /// <returns>One line.</returns>
    internal static string ProofCommits(string old, string next, DateTimeOffset at) => string.Create(CultureInfo.InvariantCulture, $"{ProofCommit(old)} → {ProofCommit(next)} · {at.ToLocalTime():yyyy-MM-dd HH:mm}");

    private static string ProofCommit(string commit) => commit.Length > 8 ? commit[..8] : commit;
}
