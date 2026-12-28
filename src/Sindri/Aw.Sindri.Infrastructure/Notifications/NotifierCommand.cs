using System.Text.RegularExpressions;

namespace Aw.Sindri.Infrastructure.Notifications;

/// <summary>
/// The process that shows a banner (see <see cref="OsascriptNotifier"/>): 'terminal-notifier', whose click runs 'sindri-ui &lt;link&gt;', which hands the
/// link to the running app. There is no osascript fallback: macOS attributes an osascript banner to Script Editor, so a click on it opens Script Editor,
/// not the app. Without terminal-notifier (or a link) no banner is shown and notifications.jsonl is the record (see <see cref="Shows"/>).
/// A link is used only when it is made of the characters a deep link has, so it can sit inside the shell command a click runs.
/// </summary>
internal static partial class NotifierCommand
{
    /// <summary>What names the app's binary, as for 'sindri' itself (docs/csharp/sindri-ui.md).</summary>
    internal const string UiVariable = "AW_SINDRI_UI";

    /// <summary>The program to start and its arguments.</summary>
    /// <param name="File">The program.</param>
    /// <param name="Arguments">Its arguments.</param>
    internal sealed record BannerProcess(string File, IReadOnlyList<string> Arguments);

    /// <summary>Whether a banner for this notice can be clicked through to the app: terminal-notifier is installed and the link is a safe deep link. Without both, no banner is shown (an osascript banner's click opens Script Editor).</summary>
    /// <param name="deepLink">The deep link text a click should open; null or unsafe for none.</param>
    /// <param name="terminalNotifier">The full path of terminal-notifier when it is installed; null otherwise.</param>
    /// <returns>True when the banner's click opens the app.</returns>
    internal static bool Shows(string? deepLink, string? terminalNotifier) =>
        terminalNotifier is { Length: > 0 } && deepLink is { Length: > 0 } && IsDeepLink(deepLink);

    /// <summary>What 'notify-send' prints when its banner is clicked: the name of the action.</summary>
    internal const string Clicked = "default";

    /// <summary>Whether the text is made of the characters a deep link has.</summary>
    /// <param name="text">The text.</param>
    /// <returns>True when it is.</returns>
    internal static bool IsDeepLink(string text) => Safe.IsMatch(text);

    /// <summary>The command for a banner; call it only when <see cref="Shows"/> holds.</summary>
    /// <param name="title">The title.</param>
    /// <param name="text">The body.</param>
    /// <param name="deepLink">The deep link text a click opens.</param>
    /// <param name="terminalNotifier">The full path of terminal-notifier.</param>
    /// <param name="uiBinary">The full path of the app's binary.</param>
    /// <returns>The command.</returns>
    internal static BannerProcess For(string title, string text, string deepLink, string terminalNotifier, string uiBinary) =>
        new(terminalNotifier, ["-title", Value(title), "-message", Value(text), "-execute", Quote(uiBinary) + " " + deepLink]);

    /// <summary>The command for a Linux banner that waits for its click ('--action' implies '--wait') and then prints <see cref="Clicked"/>.</summary>
    /// <param name="title">The title.</param>
    /// <param name="text">The body.</param>
    /// <param name="notifySend">The full path of a notify-send that knows actions.</param>
    /// <returns>The command.</returns>
    internal static BannerProcess ForNotifySendClick(string title, string text, string notifySend) =>
        new(notifySend, ["--app-name=Sindri", "--action=" + Clicked + "=Open", "--", title, Plain(text)]);

    /// <summary>
    /// The command for a Linux banner with no click. 'notify-send' decodes backslash escapes in
    /// the body and some notification servers read it as markup, so each backslash is doubled and the three markup characters are written as entities.
    /// </summary>
    /// <param name="title">The title.</param>
    /// <param name="text">The body.</param>
    /// <param name="notifySend">The full path of notify-send.</param>
    /// <returns>The command.</returns>
    internal static BannerProcess ForNotifySend(string title, string text, string notifySend) =>
        new(notifySend, ["--app-name=Sindri", "--", title, Plain(text)]);

    /// <summary>Where the app's binary is: the one AW_SINDRI_UI names, else 'sindri-ui' next to this program.</summary>
    /// <param name="environment">Reads an environment variable.</param>
    /// <param name="baseDirectory">The directory this program runs from.</param>
    /// <returns>The path.</returns>
    internal static string UiBinary(Func<string, string?> environment, string baseDirectory) =>
        environment(UiVariable) is { Length: > 0 } path ? path : Path.Combine(baseDirectory, "sindri-ui");

    /// <summary>The full path of an executable found on PATH.</summary>
    /// <param name="name">The program's name.</param>
    /// <returns>The path; null when it is not on PATH.</returns>
    internal static string? OnPath(string name) =>
        (Environment.GetEnvironmentVariable("PATH") ?? string.Empty).Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Select(directory => Path.Combine(directory, name)).FirstOrDefault(File.Exists);

    // why: terminal-notifier reads each value as a property list or as its next option, and takes a leading backslash off
    private static string Value(string value) => value is ['[' or '(' or '{' or '"' or '<' or '-' or '\\', ..] ? "\\" + value : value;

    private static string Plain(string text) => text.Replace("\\", "\\\\", StringComparison.Ordinal)
        .Replace("&", "&amp;", StringComparison.Ordinal).Replace("<", "&lt;", StringComparison.Ordinal).Replace(">", "&gt;", StringComparison.Ordinal);

    private static string Quote(string path) => "'" + path.Replace("'", "'\\''", StringComparison.Ordinal) + "'";

    [GeneratedRegex("^[A-Za-z0-9/_.:@?=-]{1,200}$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Safe { get; }
}
