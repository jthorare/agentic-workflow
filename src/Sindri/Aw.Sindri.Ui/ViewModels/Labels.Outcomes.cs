using System.Globalization;
using Aw.Kernel;

namespace Aw.Sindri.Ui.ViewModels;

/// <summary>The words of a card's proof and its before-and-after outcomes, the same on the top line, the banner, the cards and the card's details.</summary>
internal static partial class Labels
{
    /// <summary>A passing proof of the newest commit.</summary>
    public const string OutcomeProven = "Proven";

    /// <summary>A proof of an earlier commit.</summary>
    public const string OutcomeStale = "Stale (HEAD moved)";

    /// <summary>A passing proof that a person must still look at.</summary>
    public const string OutcomeSignOff = "Sign-off needed";

    /// <summary>A check ran and did not pass.</summary>
    public const string OutcomeFailed = "Proof failed";

    /// <summary>A board that asks for proof has none for this card.</summary>
    public const string OutcomeUnproven = "Unproven";

    /// <summary>The owner asked for no proof of this commit.</summary>
    public const string OutcomeExempt = "Exempt";

    /// <summary>A card on a board that never asked for proof.</summary>
    public const string OutcomeLegacy = "Legacy (pre-gate)";

    /// <summary>The numbers are there and the file behind them isn't.</summary>
    public const string OutcomePruned = "Artifact pruned";

    /// <summary>The outcomes could not be read.</summary>
    public const string OutcomesFailed = "Outcomes unavailable — Retry";

    /// <summary>The same on a line without room.</summary>
    public const string OutcomesFailedShort = "Retry";

    /// <summary>While the outcomes are read for the first time.</summary>
    public const string OutcomesReading = "Reading outcomes…";

    /// <summary>Over the list on a finished board.</summary>
    public const string OutcomesTitle = "Verified outcomes";

    /// <summary>The ratio's hint.</summary>
    public const string OutcomesShowAll = "Show every verified outcome";

    /// <summary>A filter was cleared to show the card.</summary>
    public const string OutcomeFilterCleared = "The filter was cleared to show this card";

    /// <summary>While the open card's proof is read.</summary>
    public const string ProofReading = "Reading the proof…";

    /// <summary>The button under a proof that could not be read.</summary>
    public const string ProofTryAgain = TryAgain;

    /// <summary>The button beside an outcome's values.</summary>
    public const string OutcomeOpen = "Open";

    /// <summary>A measured outcome.</summary>
    public const string OutcomeObjective = "Objective";

    /// <summary>An outcome a person judges.</summary>
    public const string OutcomeSubjective = "Subjective";

    /// <summary>The file browser did not show the file.</summary>
    public const string EvidenceNotShown = "Couldn't show the evidence file in the file browser";

    /// <summary>The evidence path leaves the proof's folder.</summary>
    internal const string EvidenceOutside = "Not opened: the evidence file is a link or is outside the proof's folder";

    /// <summary>A kind of file that could run something.</summary>
    /// <param name="extension">The file's extension, with its dot, or empty.</param>
    /// <returns>The sentence.</returns>
    internal static string EvidenceKindRefused(string extension) =>
        extension.Length == 0 ? "Not opened: the evidence file has no file type" : $"Not opened: Sindri doesn't open {extension} files from a proof";

    /// <summary>The top line's ratio.</summary>
    /// <param name="proven">How many cards are proven.</param>
    /// <param name="all">How many cards the board has.</param>
    /// <returns>"5/7 proven".</returns>
    internal static string OutcomesRatio(int proven, int all) => string.Create(CultureInfo.InvariantCulture, $"{proven}/{all} proven");

    /// <summary>The ratio on a line without room.</summary>
    /// <param name="proven">How many cards are proven.</param>
    /// <param name="all">How many cards the board has.</param>
    /// <returns>"5/7".</returns>
    internal static string OutcomesRatioShort(int proven, int all) => string.Create(CultureInfo.InvariantCulture, $"{proven}/{all}");

    /// <summary>The ratio for a screen reader.</summary>
    /// <param name="proven">How many cards are proven.</param>
    /// <param name="all">How many cards the board has.</param>
    /// <returns>One sentence.</returns>
    internal static string OutcomesRatioName(int proven, int all) =>
        string.Create(CultureInfo.InvariantCulture, $"{proven} of {all} cards proven. {OutcomesShowAll}");

    /// <summary>The button that lists the outcomes the line has no chip for.</summary>
    /// <param name="more">How many.</param>
    /// <returns>"+4 more".</returns>
    internal static string OutcomesMore(int more) => string.Create(CultureInfo.InvariantCulture, $"+{more} more");

    /// <summary>The last line of a menu that doesn't list them all.</summary>
    /// <param name="left">How many it leaves out.</param>
    /// <returns>The line.</returns>
    internal static string OutcomesLeftOut(int left) => string.Create(CultureInfo.InvariantCulture, $"{left} more on their cards");

    /// <summary>The open card's proof could not be read.</summary>
    /// <param name="error">The failure.</param>
    /// <returns>The line over its Try again button.</returns>
    internal static string ProofUnread(Error error) => "Couldn't read the proof. " + InstanceRefused(error);

    /// <summary>A card's finished state could not be read.</summary>
    /// <param name="why">The sentence of the failure.</param>
    /// <returns>The line.</returns>
    internal static string OutcomeCardFailed(string why) => "Couldn't open the card. " + why;
}
