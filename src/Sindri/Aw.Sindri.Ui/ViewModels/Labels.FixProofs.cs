using System.Globalization;
using Aw.Sindri.Contracts.Boards;

namespace Aw.Sindri.Ui.ViewModels;

internal static partial class Labels
{
    /// <summary>Over the picture of the old commit.</summary>
    public const string ProofBefore = "Before the repair";

    /// <summary>Over the picture of the new commit.</summary>
    public const string ProofAfter = "With the repair";

    /// <summary>Over the steps of the check.</summary>
    public const string ProofChecked = "What was checked";

    /// <summary>The section when a check was handed in and never ran.</summary>
    internal const string ProofNotRun = "No verdict yet";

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

    /// <summary>How often a card was checked.</summary>
    /// <param name="tally">The counts, or null when it never was.</param>
    /// <returns>One line; every other verdict and every start without one is in it.</returns>
    internal static string ProofTally(ProofTallyView? tally)
    {
        if (tally is null)
        {
            return string.Empty;
        }

        var others = tally.Others == 0 ? string.Empty : $" Another verdict {Times(tally.Others)}, {(tally.OthersHere == 0 ? "never" : Times(tally.OthersHere))} on these two commits.";
        var none = tally.WithoutVerdict == 0 ? string.Empty : $" No verdict {Times(tally.WithoutVerdict)}.";
        return $"Checked {Times(tally.Times)}.{others}{none}";
    }

    /// <summary>That a hand named the old commit.</summary>
    /// <param name="actor">Who, as Sindri recorded it; null when nobody did.</param>
    /// <returns>The sentence, or an empty text.</returns>
    internal static string ProofOldNamed(string? actor) =>
        actor is null ? string.Empty
        : actor.StartsWith("human:", StringComparison.Ordinal) ? $"The old commit was named by hand by a person ({actor})"
        : actor.StartsWith("session:", StringComparison.Ordinal) ? $"The old commit was named by hand by an agent ({actor})"
        : $"The old commit was named by hand by {actor}";

    private static string Times(int count) => count == 1 ? "once" : string.Create(CultureInfo.InvariantCulture, $"{count} times");

    /// <summary>The two commits a proof compares.</summary>
    /// <param name="old">Before the repair.</param>
    /// <param name="next">With the repair.</param>
    /// <param name="at">When the last run ended.</param>
    /// <returns>One line.</returns>
    internal static string ProofCommits(string old, string next, DateTimeOffset at)
    {
        var from = string.Equals(old, next, StringComparison.Ordinal) ? string.Empty : ProofCommit(old) + " → ";
        return string.Create(CultureInfo.InvariantCulture, $"{from}{ProofCommit(next)} · {at.ToLocalTime():yyyy-MM-dd HH:mm}");
    }

    /// <summary>A proof picture's name, with the commit it is of.</summary>
    /// <param name="side">Which of the two.</param>
    /// <param name="commit">The commit.</param>
    /// <returns>"With the repair, commit 1a2b3c4d".</returns>
    internal static string ProofPictureName(string side, string commit) => $"{side}, commit {ProofCommit(commit)}";

    private static string ProofCommit(string commit) => commit.Length > 8 ? commit[..8] : commit;
}
