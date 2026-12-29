using System.Globalization;
using System.Text.RegularExpressions;
using Aw.Kernel;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.Chat;

/// <summary>The words of every chat, and its rules for text. What is special to one other side is in <see cref="ChatSubject"/>.</summary>
internal static partial class ChatWords
{
    private const string InvalidInput = "SND-CLI-003";
    internal const string Sending = "Sending…";
    internal const string Sent = "Sent";
    internal const string NewConversation = "New conversation";
    internal const string Older = "Older messages are in the terminal";
    internal const string OlderGone = "Older messages aren't shown here";
    internal const string LeftOut = "Some messages are left out";
    internal const string LoadingOlder = "Loading older messages…";
    internal const string OlderFailed = "Couldn't load older messages. Try again";

    /// <summary>After many empty answers in a row a press or the next scroll reads on.</summary>
    internal const string OlderPaused = "Load older messages";
    internal const string NoOlder = "No older messages";
    internal const string NotSent = "Not sent: ";
    internal const string Nothing = "Nothing said yet.";
    internal const string TryRefused = "This try was refused: ";

    internal const string OnlyThere = "Commands that start with / or ! only work in the terminal.";

    internal const string HelpOnlyThere = "A message that starts with ? only works in the terminal.";

    internal const string NoCommands = "Commands that start with / or ! can't be sent from here.";

    internal const string NoHelp = "A message that starts with ? can't be sent from here.";

    // more buttons than this would bury the message
    private const int MostLinks = 3;

    /// <summary>What is spoken after a pressed read that brought messages.</summary>
    /// <param name="count">How many.</param>
    /// <returns>The words.</returns>
    internal static string Loaded(int count) =>
        count == 1 ? "1 older message loaded" : string.Create(CultureInfo.InvariantCulture, $"{count} older messages loaded");

    /// <summary>A typed or pasted text as one line: each break becomes a space that a person sees before sending.</summary>
    /// <param name="text">The text.</param>
    /// <returns>One line without control characters.</returns>
    internal static string OneLine(string? text) => Breaks.Replace(text ?? string.Empty, " ");

    /// <summary>Whether the agent would run a text as its own command. Sindri refuses such a text too.</summary>
    /// <param name="text">The text.</param>
    /// <returns>True when its first visible character is '/' or '!'.</returns>
    internal static bool IsCommand(string? text) =>
        (text ?? string.Empty).FirstOrDefault(static c => !char.IsWhiteSpace(c) && !char.IsControl(c) && char.GetUnicodeCategory(c) != UnicodeCategory.Format) is '/' or '!';

    /// <summary>What a bubble says once Sindri answered.</summary>
    /// <param name="outcome">Sindri's word for what became of the text.</param>
    /// <param name="lookThere">What sends the person to the terminal, for an outcome this app doesn't know too.</param>
    /// <returns>The words.</returns>
    internal static string After(string outcome, string lookThere) =>
        string.Equals(outcome, "delivered", StringComparison.Ordinal) || string.Equals(outcome, "sent", StringComparison.Ordinal) ? Sent : lookThere;

    /// <summary>Why Sindri typed nothing.</summary>
    /// <param name="refused">Its answer.</param>
    /// <param name="text">The text.</param>
    /// <param name="subject">The other side.</param>
    /// <returns>The line for the box.</returns>
    internal static string WhyNot(Error refused, string text, ChatSubject subject) =>
        text.StartsWith('?') && string.Equals(refused.Code, InvalidInput, StringComparison.Ordinal) ? subject.NoHelp : NotSent + UntrustedText.Line(refused.Message);

    /// <summary>Why Sindri typed nothing this time, of a text that an earlier try may have sent: it never says that the text was not sent.</summary>
    /// <param name="refused">Its answer.</param>
    /// <param name="text">The text.</param>
    /// <param name="subject">The other side.</param>
    /// <returns>The line for the box.</returns>
    internal static string WhyNotThisTry(Error refused, string text, ChatSubject subject)
    {
        var why = WhyNot(refused, text, subject);
        return why.StartsWith(NotSent, StringComparison.Ordinal) ? TryRefused + why[NotSent.Length..] : why;
    }

    /// <summary>
    /// The links a message names: https pages, and the files and web addresses of the computer. Each says what it opens, a pull request by its number, a file by its
    /// name and any other page by its host; where two would read the same, they show their addresses. A screen reader gets the address.
    /// </summary>
    /// <param name="text">The message.</param>
    /// <returns>At most three links.</returns>
    internal static IReadOnlyList<CardLink> LinksIn(string text)
    {
        Uri[] pages =
        [
            .. Links.Matches(text).Select(static m => m.Value.TrimEnd('.', ',', ';', ':', '!', '?'))
                .Distinct(StringComparer.Ordinal)
                .Select(static found => Uri.TryCreate(found, UriKind.Absolute, out var page) && IsLink(page) ? page : null)
                .OfType<Uri>()
                .OrderBy(static p => CardLink.IsOnComputer(p))   // why: what the phone can open is not pushed out by files
                .Take(MostLinks),
        ];
        var words = Array.ConvertAll(pages, Opens);
        return [.. pages.Select((page, i) => new CardLink(words.Where(w => string.Equals(w, words[i], StringComparison.Ordinal)).Skip(1).Any() ? CardLink.Plain(page) : words[i], page))];
    }

    // why: a plain page of the web stays text; a file and the computer's own server are links only to say where they open
    private static bool IsLink(Uri page) => page.UserInfo.Length == 0 && (string.Equals(page.Scheme, Uri.UriSchemeHttps, StringComparison.Ordinal) || CardLink.IsOnComputer(page));

    // why: only github.com's own pull request pages are named by their number; anywhere else a path can say anything
    private static string Opens(Uri page) =>
        page.IsFile ? "Open " + (page.Segments[^1].TrimEnd('/') is { Length: > 0 } name ? name : "file")
        : string.Equals(page.IdnHost, "github.com", StringComparison.Ordinal) && page.IsDefaultPort && PullRequest.Match(page.AbsolutePath) is { Success: true } pull
            ? "Open pull request " + pull.Groups["number"].Value
            : "Open " + CardLink.Host(page);

    [GeneratedRegex(@"[\p{Cc}\u2028\u2029]+", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Breaks { get; }

    [GeneratedRegex("""(?<![A-Za-z])(?:https?|file)://[^\s<>"'`()\[\]{}|\\]+""", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Links { get; }

    [GeneratedRegex("^/[^/]+/[^/]+/pull/(?<number>[0-9]+)(?:/|$)", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex PullRequest { get; }
}
