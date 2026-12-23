using System.Globalization;
using System.Text.RegularExpressions;
using Aw.Kernel;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.Mate;

/// <summary>The words of the chat with the Mate, and its rules for text.</summary>
internal static partial class MateChatWords
{
    private const string InvalidInput = "SND-CLI-003";
    internal const string Sending = "Sending…";
    internal const string Sent = "Sent";
    internal const string Lost = "May not have arrived";
    internal const string LookThere = "May not have arrived. Look in the terminal.";
    internal const string NewConversation = "New conversation";
    internal const string Older = "Older messages are in the terminal";
    internal const string LeftOut = "Some messages are left out";
    internal const string TapAgain = "The Mate has a new conversation. Tap Send again to send this to it.";
    internal const string Waiting = "Waiting for the Mate's chat…";
    internal const string NoChat = "Chat isn't available for this Mate. Use its terminal.";
    internal const string Nothing = "Nothing said yet.";

    internal const string OnlyThere = "Commands that start with / or ! only work in the terminal.";

    internal const string HelpOnlyThere = "A message that starts with ? only works in the terminal.";

    // more buttons than this would bury the message
    private const int MostLinks = 3;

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
    /// <returns>The words; an outcome this app doesn't know sends the person to the terminal.</returns>
    internal static string After(string outcome) =>
        string.Equals(outcome, "delivered", StringComparison.Ordinal) || string.Equals(outcome, "sent", StringComparison.Ordinal) ? Sent : LookThere;

    /// <summary>Why Sindri typed nothing.</summary>
    /// <param name="refused">Its answer.</param>
    /// <param name="text">The text.</param>
    /// <returns>The line for the box.</returns>
    internal static string WhyNot(Error refused, string text) =>
        text.StartsWith('?') && string.Equals(refused.Code, InvalidInput, StringComparison.Ordinal) ? HelpOnlyThere : "Not sent: " + UntrustedText.Line(refused.Message);

    /// <summary>The web pages a message names, https only. Each shows its whole address, so nothing hides behind a word.</summary>
    /// <param name="text">The message.</param>
    /// <returns>At most three links.</returns>
    internal static IReadOnlyList<CardLink> LinksIn(string text) =>
    [
        .. Links.Matches(text).Select(static m => m.Value.TrimEnd('.', ',', ';', ':', '!', '?'))
            .Distinct(StringComparer.Ordinal)
            .Select(static found => Uri.TryCreate(found, UriKind.Absolute, out var page) && string.Equals(page.Scheme, Uri.UriSchemeHttps, StringComparison.Ordinal) && page.UserInfo.Length == 0 ? page : null)
            .OfType<Uri>()
            .Take(MostLinks)
            .Select(static page => new CardLink(page.AbsoluteUri, page)),
    ];

    [GeneratedRegex(@"[\p{Cc}\u2028\u2029]+", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Breaks { get; }

    [GeneratedRegex("""https://[^\s<>"'`()\[\]{}|\\]+""", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Links { get; }
}
