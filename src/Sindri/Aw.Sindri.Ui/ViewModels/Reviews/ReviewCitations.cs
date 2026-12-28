using System.Globalization;

namespace Aw.Sindri.Ui.ViewModels.Reviews;

/// <summary>
/// The citations a Cmd+click (Ctrl+click off macOS) puts in the review chat's input (#5525 R3): one short bracketed line per PR, file, diff line, comment or CI check, so the agent
/// reads exactly what the reviewer pointed at. Each is one line, with text cut to 120 characters.
/// </summary>
internal static class ReviewCitations
{
    private const int MaxText = 120;

    /// <summary>The PR itself: "[PR acme/api#7 "Add retry budget"]".</summary>
    /// <param name="repo">owner/name.</param>
    /// <param name="number">The PR number.</param>
    /// <param name="title">The title.</param>
    /// <returns>The citation.</returns>
    internal static string Pull(string repo, int number, string title) => string.Create(CultureInfo.InvariantCulture, $"[PR {repo}#{number} \"{Cut(title)}\"]");

    /// <summary>A file of the diff: "[file src/Sync.cs]".</summary>
    /// <param name="path">The file's path.</param>
    /// <returns>The citation.</returns>
    internal static string File(string path) => $"[file {path}]";

    /// <summary>A diff line: "[src/Sync.cs:42 new `return x;`]".</summary>
    /// <param name="path">The file's path.</param>
    /// <param name="number">The line number on its side.</param>
    /// <param name="side">new or old.</param>
    /// <param name="text">The line's text.</param>
    /// <returns>The citation.</returns>
    internal static string Line(string path, int number, string side, string text) => string.Create(CultureInfo.InvariantCulture, $"[{path}:{number} {side} `{Cut(text)}`]");

    /// <summary>A comment or review on the PR: "[comment by sam: "Guard the null."]".</summary>
    /// <param name="author">The author's login.</param>
    /// <param name="text">The comment's text.</param>
    /// <returns>The citation.</returns>
    internal static string Comment(string author, string text) => $"[comment by {author}: \"{Cut(text)}\"]";

    /// <summary>A CI check: "[check ci/build: failing]".</summary>
    /// <param name="name">The check's name.</param>
    /// <param name="status">Its status word.</param>
    /// <returns>The citation.</returns>
    internal static string Check(string name, string status) => $"[check {name}: {status}]";

    /// <summary>Adds a citation to what the reviewer already typed: a space between, and one after so typing goes on.</summary>
    /// <param name="draft">The input's text.</param>
    /// <param name="citation">The citation.</param>
    /// <returns>The new text.</returns>
    internal static string Append(string draft, string citation)
    {
        ArgumentNullException.ThrowIfNull(draft);
        ArgumentNullException.ThrowIfNull(citation);
        return (draft.Length == 0 || char.IsWhiteSpace(draft[^1]) ? draft : draft + " ") + citation + " ";
    }

    private static string Cut(string text)
    {
        var flat = string.Join(' ', text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)).Replace('"', '\'');
        return flat.Length <= MaxText ? flat : flat[..(MaxText - 1)] + "…";
    }
}
