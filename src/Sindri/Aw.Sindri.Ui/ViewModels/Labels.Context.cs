using System.Globalization;

namespace Aw.Sindri.Ui.ViewModels;

/// <summary>The app's own copy (<see cref="Labels"/>, continued): the Context page (screens spec §4.4). Words shared by the page's stages live here; each stage adds its own words to its own Labels.Context*.cs partial. Never a served sentence.</summary>
internal static partial class Labels
{
    /// <summary>The page head before any map has been read.</summary>
    internal const string ContextNoMap = "No context map yet";

    /// <summary>The key hints under the concepts list.</summary>
    internal const string ContextKeysConcepts = "↑ ↓ move · Enter open · p pin · / ask · Esc back";

    /// <summary>The key hints under the Files list.</summary>
    internal const string ContextKeysFiles = "↑ ↓ move · Enter open · / ask · Esc back";

    /// <summary>The key hints under the map and its item list.</summary>
    internal const string ContextKeysMap = "↑ ↓ move · Enter open · / ask · Esc up a layer";

    /// <summary>The anchor box's name.</summary>
    internal const string ContextAnchor = "Ask a question";

    /// <summary>The head of a read: how many topics it was asked about. The map's version is in the answer's closed disclosure, not up front.</summary>
    /// <param name="anchors">How many anchors were found.</param>
    /// <returns>The head line.</returns>
    internal static string ContextHead(int anchors) =>
        string.Create(CultureInfo.InvariantCulture, $"{anchors} {(anchors == 1 ? "topic" : "topics")}");

    /// <summary>The head of a read that came from a question: how many topics the question found.</summary>
    /// <param name="topics">How many anchors the question resolved to.</param>
    /// <returns>The head line.</returns>
    internal static string ContextFromQuestion(int topics) =>
        string.Create(CultureInfo.InvariantCulture, $"From your question: {topics} {(topics == 1 ? "topic" : "topics")}");

    /// <summary>The name of the list of files the engine returned for a question (#2974).</summary>
    internal const string ContextAnswerFiles = "Files the answer names";

    /// <summary>The list of test files that cover the answer's files.</summary>
    internal const string ContextAnswerTests = "Tests that cover them";

    /// <summary>The line under a file the tests cover.</summary>
    /// <param name="paths">The covering test files' paths.</param>
    /// <returns>The line; empty when none.</returns>
    internal static string ContextTestedBy(IReadOnlyList<string> paths) =>
        paths.Count == 0 ? string.Empty : "Tested by " + string.Join(", ", paths.Select(p => p[(p.LastIndexOf('/') + 1)..]));

    private const int CalledFromNames = 3;

    /// <summary>The line under a file that files outside the answer call into.</summary>
    /// <param name="paths">The calling files' paths.</param>
    /// <returns>The line: the count, then the first names and how many more; empty when none.</returns>
    internal static string ContextCalledFrom(IReadOnlyList<string> paths)
    {
        if (paths.Count == 0)
        {
            return string.Empty;
        }

        var names = string.Join(", ", paths.Take(CalledFromNames).Select(p => p[(p.LastIndexOf('/') + 1)..]));
        var more = paths.Count > CalledFromNames ? string.Create(CultureInfo.InvariantCulture, $" and {paths.Count - CalledFromNames} more") : string.Empty;
        return string.Create(CultureInfo.InvariantCulture, $"Called from {paths.Count} outside {(paths.Count == 1 ? "file" : "files")}: {names}{more}");
    }

    /// <summary>The line under the files list when the answer named more files than it shows.</summary>
    /// <param name="more">How many files the list leaves off.</param>
    /// <returns>The line.</returns>
    internal static string ContextAnswerFilesMore(int more) =>
        string.Create(CultureInfo.InvariantCulture, $"and {more} more {(more == 1 ? "file" : "files")}");

    /// <summary>What a stage that draws no nodes says when the question named files.</summary>
    /// <param name="files">How many files the answer named.</param>
    /// <returns>The sentence.</returns>
    internal static string ContextStageEmptyWithFiles(int files) =>
        string.Create(CultureInfo.InvariantCulture, $"The map draws nothing for this question, but the answer names {files} {(files == 1 ? "file" : "files")}. They are listed above.");

    /// <summary>What a stage that draws no nodes says when the question named no files either.</summary>
    internal const string ContextStageEmpty = "The map draws nothing for this question.";

    /// <summary>The word for an anchor the map does not hold.</summary>
    internal const string ContextNotFound = "not found";

    /// <summary>The suggested anchors' name.</summary>
    internal const string ContextSuggestions = "Did you mean";

    /// <summary>The word for an untrusted label.</summary>
    internal const string ContextUntrusted = "untrusted";

    /// <summary>The word for an anchor node in a band.</summary>
    internal const string ContextAnchorTag = "topic";

    /// <summary>The note while an item's context is read.</summary>
    /// <param name="item">The item's id.</param>
    /// <returns>The note.</returns>
    internal static string ContextItemLoading(string item) => $"Reading the context of {item}…";

    /// <summary>The note when the item has no frozen scope: the map shown is its repo's.</summary>
    /// <param name="item">The item's id.</param>
    /// <param name="repo">The item's repo, or null when it is not known.</param>
    /// <returns>The note.</returns>
    internal static string ContextItemUnscoped(string item, string? repo) =>
        $"No scope yet for {item}; showing " + (repo is null ? "the whole map" : $"{repo}'s map");

    /// <summary>The note when Sindri does not know the item.</summary>
    /// <param name="item">The item's id.</param>
    /// <returns>The note.</returns>
    internal static string ContextItemUnknown(string item) => $"{item} isn't known to Sindri";

    /// <summary>The note when the item's context could not be read.</summary>
    /// <param name="item">The item's id.</param>
    /// <param name="reason">Why.</param>
    /// <returns>The note.</returns>
    internal static string ContextItemFailed(string item, string reason) => $"Could not read the context of {item}: {reason}";

    /// <summary>The reason when there is no connection to the control plane.</summary>
    internal const string ContextItemUnreachable = "the control plane is not reachable";

    /// <summary>The reason when Sindri answered the item read with an error that is not "unknown id".</summary>
    internal const string ContextItemUnreadable = "Sindri couldn't read it";

    /// <summary>The line when a question or a name is not on the map.</summary>
    /// <param name="asked">What was typed.</param>
    /// <returns>"Nothing matches 'Tab groups'."</returns>
    internal static string ContextNothingMatches(string asked) =>
        $"Nothing matches '{asked}'.";

    /// <summary>The line when a name is the name of several items.</summary>
    /// <param name="asked">What was typed.</param>
    /// <returns>"'Pane' names several items. Pick one."</returns>
    internal static string ContextSeveralMatch(string asked) => $"'{asked}' names several items. Pick one.";

    /// <summary>The line when a name is no item's name but "Did you mean" choices follow it.</summary>
    /// <param name="asked">What was typed.</param>
    /// <returns>"No item is named 'Invoice'."</returns>
    internal static string ContextNoItemNamed(string asked) => $"No item is named '{asked}'.";

    /// <summary>A refusal of a search in the app's own words: the miss and the several-match codes are worded here, any other keeps the server's sentence without its command-line hint.</summary>
    /// <param name="code">The refusal's code.</param>
    /// <param name="message">The server's sentence.</param>
    /// <param name="asked">What was typed.</param>
    /// <param name="hasChoices">Whether "Did you mean" choices are drawn under the line.</param>
    /// <returns>The words for the banner.</returns>
    internal static string ContextRefusal(string code, string message, string asked, bool hasChoices)
    {
        if (string.Equals(code, "SND-CONTEXT-003", StringComparison.Ordinal))
        {
            return hasChoices ? ContextNoItemNamed(asked) : ContextNothingMatches(asked);
        }

        if (string.Equals(code, "SND-CONTEXT-037", StringComparison.Ordinal))
        {
            return ContextSeveralMatch(asked);
        }

        return ContextProblem(code, message);
    }

    /// <summary>The line for any other refusal on the Context page: a missing draft in plain words, else the server's sentence without its command-line hint.</summary>
    /// <param name="code">The refusal's code.</param>
    /// <param name="message">The server's sentence.</param>
    /// <returns>"There is no draft map yet.", or the sentence cut before " (fix: ...)".</returns>
    internal static string ContextProblem(string code, string message)
    {
        if (string.Equals(code, "SND-CONTEXT-044", StringComparison.Ordinal))
        {
            return "There is no draft map yet.";
        }

        if (string.Equals(code, "SND-CONTEXT-030", StringComparison.Ordinal))
        {
            return "There is no map yet.";
        }

        var hint = message.IndexOf(" (fix:", StringComparison.Ordinal);
        return hint < 0 ? message : message[..hint];
    }
}
