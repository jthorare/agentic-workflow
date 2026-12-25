using System.Globalization;
using Aw.Kernel;

namespace Aw.Sindri.Ui.ViewModels;

/// <summary>The app's own copy (<see cref="Labels"/>, continued): the Linear issue sheet's edit form, its banners and its discard question (Linear hub spec §3 and §8).</summary>
internal static partial class Labels
{
    /// <summary>The Save button.</summary>
    internal const string LinearSave = "Save";

    /// <summary>The comment box's Post button.</summary>
    internal const string LinearPost = "Post";

    /// <summary>The line after a posted comment.</summary>
    internal const string LinearPosted = "Posted";

    /// <summary>The line after a posted comment Linear was slow to answer.</summary>
    internal const string LinearPostedSlow = "Posted (Linear was slow to answer)";

    /// <summary>The line after a comment or a reply Linear took whose event Sindri could not record (#5485): nothing brings that record later, and a second send would post it twice.</summary>
    internal const string LinearPostedNotRecorded = "Posted in Linear, but Sindri couldn't record it. Don't post it again.";

    /// <summary>The line after an edit Linear took whose event Sindri could not record (#5485).</summary>
    internal const string LinearSavedNotRecorded = "Saved in Linear, but Sindri couldn't record it. Don't save it again.";

    /// <summary>The warning code of a write Linear took that Sindri's store missed; the next sync brings it. Every other warning code is a failed event record.</summary>
    internal const string LinearStoreMissedCode = "SND-LINEAR-013";

    /// <summary>Whether a write's warning says Sindri could not record its event (and not only that the store missed it).</summary>
    internal static bool LinearNotRecorded(string? warning) => warning is not null && !string.Equals(warning, LinearStoreMissedCode, StringComparison.Ordinal);

    /// <summary>The line after a comment with no answer; Retry sits beside it.</summary>
    internal const string LinearCommentUnknown = "Linear didn't confirm the comment. Retry?";

    /// <summary>The line under a comment over the cap.</summary>
    internal const string LinearCommentCap = "Comments can be up to 65,536 characters.";

    /// <summary>The discard question's line for a typed comment.</summary>
    internal const string LinearCommentNotPosted = "Your comment isn't posted yet.";

    /// <summary>The discard question's line for a comment with no answer.</summary>
    internal const string LinearCommentMayBePosted = "Your comment may already be in Linear.";

    /// <summary>The line beside an unconfirmed comment's Discard button.</summary>
    internal const string LinearCommentDiscardNote = LinearCommentMayBePosted + " Discard only clears it here.";

    /// <summary>The button that drops an unconfirmed comment.</summary>
    internal const string LinearDiscardComment = "Discard comment";

    /// <summary>The comment box's accessible name.</summary>
    internal const string LinearCommentName = "Comment";

    /// <summary>The comment box's placeholder.</summary>
    internal const string LinearCommentPlaceholder = "Write a comment";

    /// <summary>The Save button while the request runs.</summary>
    internal const string LinearSending = "Sending…";

    /// <summary>The title box's label (and its name in the dirty line).</summary>
    internal const string LinearIssueTitle = "Title";

    /// <summary>The clear entry of the cycle picker.</summary>
    internal const string LinearNoCycle = "No cycle";

    /// <summary>The Connect button of the write-access banner.</summary>
    internal const string LinearConnectButton = "Connect";

    /// <summary>The banner over an issue Sindri may not write to for want of a write key.</summary>
    internal const string LinearWriteAccess = "Edits need write access.";

    /// <summary>The line after an edit Linear already had.</summary>
    internal const string LinearAlreadySaved = "Already saved. Linear has your change.";

    /// <summary>The line after an edit Linear took but Sindri could not store yet.</summary>
    internal const string LinearSavedAfterSync = "Saved in Linear; Sindri shows it after the next sync.";

    /// <summary>The line after a save with no answer; Retry sits beside it.</summary>
    internal const string LinearUnknown = "Linear didn't confirm it. Retry?";

    /// <summary>The Retry button.</summary>
    internal const string LinearRetry = "Retry";

    /// <summary>The conflict banner's second line.</summary>
    internal const string LinearConflictNote = "Nothing was sent. The fields below differ from what you opened; Linear's value is next to yours.";

    /// <summary>One conflicting field's button.</summary>
    internal const string LinearUseLinears = "Use Linear's";

    /// <summary>The conflict banner's button that takes Linear's value for every listed field.</summary>
    internal const string LinearUseLinearsAll = "Use Linear's for all";

    /// <summary>The conflict banner's button that sends the owner's values again against what Linear just showed.</summary>
    internal const string LinearSaveMine = "Save mine anyway";

    /// <summary>The discard question's way back.</summary>
    internal const string LinearKeepEditing = "Keep editing";

    /// <summary>The discard question's way out.</summary>
    internal const string LinearDiscard = "Discard";

    /// <summary>The line after an applied save.</summary>
    /// <param name="time">When Linear says the issue changed, HH:mm.</param>
    /// <returns>"Saved. The fields show Linear's answer (10:06)."</returns>
    internal static string LinearSaved(string time) => $"Saved. The fields show Linear's answer ({time}).";

    /// <summary>The line after 15 s without an answer.</summary>
    /// <param name="key">The issue.</param>
    /// <returns>"Linear didn't confirm it. Checking ENG-12…"</returns>
    internal static string LinearChecking(string key) => $"Linear didn't confirm it. Checking {key}…";

    /// <summary>The conflict banner.</summary>
    /// <param name="key">The issue.</param>
    /// <param name="time">When Linear changed it, HH:mm.</param>
    /// <returns>"ENG-12 changed in Linear at 10:01."</returns>
    internal static string LinearConflictHeadline(string key, string time) => $"{key} changed in Linear at {time}.";

    /// <summary>The footer's line after a conflict.</summary>
    /// <param name="headline">The banner's first line.</param>
    /// <returns>"Not saved. ENG-12 changed in Linear at 10:01. See the top of the sheet."</returns>
    internal static string LinearNotSaved(string headline) => $"Not saved. {headline} See the top of the sheet.";

    /// <summary>The banner when nobody changed Linear and the sheet's text is a copy with something left out.</summary>
    /// <param name="key">The issue.</param>
    /// <param name="fields">"title", "description" or both.</param>
    /// <returns>"Linear's description of ENG-12 holds more than the text you edited. Saving would delete that."</returns>
    internal static string LinearLeftOutHeadline(string key, string fields) => $"Linear's {fields} of {key} {(fields.Contains(" and ", StringComparison.Ordinal) ? "hold" : "holds")} more than the text you edited. Saving would delete that.";

    /// <summary>One conflicting field's values.</summary>
    /// <param name="linear">What Linear has.</param>
    /// <param name="yours">What the owner picked.</param>
    /// <returns>"Linear: Medium · yours: High".</returns>
    internal static string LinearConflictText(string linear, string yours) => $"Linear: {linear} · yours: {yours}";

    /// <summary>The banner after a rate limit.</summary>
    /// <param name="time">When to try again, HH:mm.</param>
    /// <returns>"Linear's rate limit: try again after 10:47".</returns>
    internal static string LinearRateLimited(string time) => $"Linear's rate limit: try again after {time}";

    /// <summary>The banner over an issue of a team the owner did not pick.</summary>
    /// <param name="team">The team key.</param>
    /// <returns>"ENG isn't one of your teams in Sindri."</returns>
    internal static string LinearTeamNotPicked(string team) => $"{team} isn't one of your teams in Sindri.";

    /// <summary>The dirty line beside Save.</summary>
    /// <param name="fields">The names of the changed fields, in grid order.</param>
    /// <returns>"2 changes: State, Priority".</returns>
    internal static string LinearDirtyLine(IReadOnlyList<string> fields) =>
        fields.Count == 0 ? string.Empty : string.Create(CultureInfo.InvariantCulture, $"{fields.Count} {(fields.Count == 1 ? "change" : "changes")}: ") + string.Join(", ", fields);

    /// <summary>The discard question.</summary>
    /// <param name="key">The issue.</param>
    /// <returns>"Discard changes to ENG-12?"</returns>
    internal static string LinearDiscardHeading(string key) => $"Discard changes to {key}?";

    /// <summary>The discard question's body.</summary>
    /// <param name="fields">The names of the changed fields.</param>
    /// <param name="typed">A sentence for each typed text that leaving drops (<see cref="LinearCommentNotPosted"/>, <see cref="LinearReplyMayBePosted"/>, ...).</param>
    /// <returns>"Your edits to State and Priority aren't saved yet.", "Your comment isn't posted yet." or both, the edits first.</returns>
    internal static string LinearDiscardBody(IReadOnlyList<string> fields, IReadOnlyList<string> typed)
    {
        var edits = fields.Count == 0 ? string.Empty : "Your edits to " + (fields.Count == 1 ? fields[0] : string.Join(", ", fields.Take(fields.Count - 1)) + " and " + fields[^1]) + " aren't saved yet.";
        var said = edits.Length == 0 ? typed : typed.Prepend(edits);
        return string.Join(' ', said);
    }

    /// <summary>A picker that cannot offer choices yet.</summary>
    /// <param name="team">The team key.</param>
    /// <param name="what">states, members, cycles or labels.</param>
    /// <returns>"ENG's states haven't synced yet".</returns>
    internal static string LinearLookupNotSynced(string team, string what) => $"{team}'s {what} haven't synced yet";

    /// <summary>A picker whose choices could not be read.</summary>
    /// <param name="team">The team key.</param>
    /// <param name="what">states, members, cycles or labels.</param>
    /// <returns>"Couldn't load ENG's states".</returns>
    internal static string LinearLookupFailed(string team, string what) => $"Couldn't load {team}'s {what}";

    /// <summary>A field's name in the dirty line and the discard question.</summary>
    /// <param name="value">The field's name and value.</param>
    /// <returns>"State: Done, changed".</returns>
    internal static string LinearChangedName(string value) => value + ", changed";

    /// <summary>The banner for a refused save (Linear hub spec §8).</summary>
    /// <param name="error">The refusal.</param>
    /// <param name="team">The issue's team key.</param>
    /// <param name="key">The issue.</param>
    /// <returns>§8's text for the code; the server's own message for a code whose text names a value only it knows.</returns>
    internal static string LinearWriteError(Error error, string team, string key) => error.Code switch
    {
        "SND-LINEAR-002" => LinearWriteAccess,
        "SND-LINEAR-003" => LinearTeamNotPicked(team),
        "SND-LINEAR-004" => "Linear refused the write key. Make a new one with write permission.",
        "SND-LINEAR-005" => $"No issue {key} in your teams (deleted, moved, or not synced yet).",
        "SND-LINEAR-010" => "Couldn't reach Linear, so nothing was changed. Try again.",
        _ => UntrustedText.Line(error.Message),
    };

    /// <summary>The banner for a refused Retry. The first send may have landed, so no text here says that nothing changed.</summary>
    /// <param name="error">The refusal of the Retry.</param>
    /// <param name="team">The issue's team key.</param>
    /// <param name="key">The issue.</param>
    /// <returns>"Couldn't reach Linear. Try again." when Linear was unreachable; otherwise <see cref="LinearWriteError"/>'s text.</returns>
    internal static string LinearRetryError(Error error, string team, string key) =>
        string.Equals(error.Code, "SND-LINEAR-010", StringComparison.Ordinal) ? "Couldn't reach Linear. Try again." : LinearWriteError(error, team, key);

    /// <summary>The page's line when the filter bar's choices could not all be read.</summary>
    internal static string LinearChoicesFailed(Error error) => "Couldn't load all filter choices. " + LinearReadReason(error);
}
