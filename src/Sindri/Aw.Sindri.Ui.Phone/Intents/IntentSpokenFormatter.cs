using System.Globalization;
using Aw.Redaction;
using Aw.Sindri.Contracts;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Contracts.Reviews;
using Aw.Sindri.Ui.Phone.Platform;

namespace Aw.Sindri.Ui.Phone.Intents;

/// <summary>
/// Formats natural D5 unredacted spoken answers and visual card snippets for headless intents, scrubbing every text field through tier-0
/// <see cref="IRedactor"/> (<see cref="Redactor.Default"/>) before truncating so credentials never leak.
/// </summary>
internal sealed class IntentSpokenFormatter(IRedactor? redactor = null)
{
    /// <summary>Maximum spoken sentence length (agent default).</summary>
    internal const int MaxSpokenChars = 280;

    /// <summary>Maximum visual card snippet items returned per response (agent default).</summary>
    internal const int MaxItems = 5;

    private readonly IRedactor _redactor = redactor ?? Redactor.Default;

    /// <summary>Scrubs <paramref name="text"/> through <see cref="IRedactor"/> and collapses line breaks into single spaces.</summary>
    /// <param name="text">The raw text to scrub.</param>
    /// <returns>The scrubbed single-line text.</returns>
    internal string Scrub(string? text) => ScrubbedText.Clean(text, _redactor);

    /// <summary>Truncates already-scrubbed text cleanly to <paramref name="maxChars"/> characters.</summary>
    /// <param name="text">The scrubbed text.</param>
    /// <param name="maxChars">The maximum length.</param>
    /// <returns>The bounded string.</returns>
    internal static string TruncateText(string text, int maxChars = MaxSpokenChars)
    {
        if (string.IsNullOrEmpty(text) || text.Length <= maxChars)
        {
            return text;
        }

        if (maxChars <= 3)
        {
            return text[..maxChars];
        }

        var budget = maxChars - 3;
        var cut = text.LastIndexOf(' ', budget);
        var prefix = cut >= budget / 2 ? text[..cut] : text[..budget];
        return prefix.TrimEnd(',', ';', ':', '.', ' ') + "...";
    }

    /// <summary>Formats an optional computer location suffix (" on &lt;Mac&gt;") when multi-computer or explicitly requested.</summary>
    /// <param name="computerName">The target computer name.</param>
    /// <param name="multiComputer">True when more than one computer is paired.</param>
    /// <param name="alwaysInclude">True for empty states where naming the computer clarifies the answer.</param>
    /// <returns>The suffix or an empty string.</returns>
    internal string WhereSuffix(string computerName, bool multiComputer, bool alwaysInclude = false) =>
        FormatWhereSuffix(Scrub(computerName), multiComputer, alwaysInclude);

    /// <summary>Formats a CheckNeedsYou response from live Needs You rows.</summary>
    internal IntentResponse FormatNeedsYou(IReadOnlyList<NeedsYouRowView> rows, string computerId, string computerName, bool multiComputer)
    {
        var mac = Scrub(computerName);
        return FormatList(
            rows,
            r => new IntentSnippetItem(r.Id, Scrub(r.Title), Scrub(r.Reason), r.HighRisk == false ? "low-risk" : "high-risk"),
            new ListFormat(
                computerId,
                mac,
                multiComputer,
                "No items waiting",
                count => $"{CountLabel(count, "item waiting", "items waiting")}{FormatWhereSuffix(mac, multiComputer)}"));
    }

    /// <summary>The pull requests that wait for the owner's review. Siri and the widgets count the same ones.</summary>
    internal static List<ReviewRowView> WaitingRows(ReviewList list) =>
        [.. list.Groups
            .Where(static g => string.Equals(g.Kind, "waiting", StringComparison.OrdinalIgnoreCase))
            .SelectMany(static g => g.Sections)
            .SelectMany(static s => s.Rows)];

    /// <summary>Formats a CheckReviews response from live review rows waiting on the owner.</summary>
    internal IntentResponse FormatReviews(ReviewList list, string computerId, string computerName, bool multiComputer)
    {
        var mac = Scrub(computerName);
        if (list.Connect is not null || list.LoginPrompt is not null)
        {
            var prompt = TruncateText($"Open Sindri to connect GitHub for reviews{FormatWhereSuffix(mac, multiComputer, alwaysInclude: true)}.");
            return IntentResponse.Foreground("reviews_setup", prompt, "reviews") with { ComputerId = computerId, ComputerName = mac };
        }

        var waiting = WaitingRows(list);
        return FormatList(
            waiting,
            r => new IntentSnippetItem($"{r.Repo}#{r.Number.ToString(CultureInfo.InvariantCulture)}", Scrub(r.Title), Scrub(r.Repo), r.Ci),
            new ListFormat(
                computerId,
                mac,
                multiComputer,
                "No PRs waiting for review",
                count => $"{CountLabel(count, "PR waiting for review", "PRs waiting for review")}{FormatWhereSuffix(mac, multiComputer)}"));
    }

    /// <summary>Formats a CheckBoardStatus summary for one board.</summary>
    internal IntentResponse FormatBoardStatus(ComposedBoardView composed, string computerId, string computerName, bool multiComputer)
    {
        var mac = Scrub(computerName);
        var boardName = Scrub(composed.Board.Name);
        var cards = composed.Cards ?? [];
        return FormatList(
            cards,
            c => new IntentSnippetItem(c.Card.Id, Scrub(c.Card.Title), Scrub(c.Card.Column), c.Status is null ? null : Scrub(c.Status.Word)),
            new ListFormat(
                computerId,
                mac,
                multiComputer,
                $"No active cards on {boardName}",
                count => $"{boardName}{FormatWhereSuffix(mac, multiComputer)} has {CountLabel(count, "active card", "active cards")}"));
    }

    /// <summary>Formats a board list summary when no specific board was named.</summary>
    internal IntentResponse FormatBoardList(IReadOnlyList<BoardRowView> boards, string computerId, string computerName, bool multiComputer)
    {
        var mac = Scrub(computerName);
        return FormatList(
            boards,
            b => new IntentSnippetItem(b.Id, Scrub(b.Name), b.Repo is null ? null : Scrub(b.Repo)),
            new ListFormat(
                computerId,
                mac,
                multiComputer,
                "No boards found",
                count => $"{CountLabel(count, "board", "boards")}{FormatWhereSuffix(mac, multiComputer)}"));
    }

    private static IntentResponse FormatList<T>(
        IReadOnlyList<T> items,
        Func<T, IntentSnippetItem> toSnippet,
        ListFormat format)
    {
        if (items.Count == 0)
        {
            var empty = TruncateText($"{format.EmptyPrefix}{FormatWhereSuffix(format.ScrubbedComputer, format.MultiComputer, alwaysInclude: true)}.");
            return new IntentResponse(Ok: true, empty) { ComputerId = format.ComputerId, ComputerName = format.ScrubbedComputer, Items = [] };
        }

        var snippets = items.Take(MaxItems).Select(toSnippet).ToList();
        var spoken = TruncateText($"{format.Heading(items.Count)}: {JoinTitles(snippets)}.");
        return new IntentResponse(Ok: true, spoken) { ComputerId = format.ComputerId, ComputerName = format.ScrubbedComputer, Items = snippets };
    }

    private static string FormatWhereSuffix(string scrubbedName, bool multiComputer, bool alwaysInclude = false) =>
        scrubbedName.Length > 0 && (multiComputer || alwaysInclude) ? $" on {scrubbedName}" : string.Empty;

    private static string CountLabel(int count, string singular, string plural) =>
        count == 1 ? $"1 {singular}" : $"{count.ToString(CultureInfo.InvariantCulture)} {plural}";

    private static string JoinTitles(IReadOnlyList<IntentSnippetItem> snippets) =>
        string.Join(", ", snippets.Select(static s => s.Title).Where(static t => t.Length > 0));

    private readonly record struct ListFormat(
        string ComputerId,
        string ScrubbedComputer,
        bool MultiComputer,
        string EmptyPrefix,
        Func<int, string> Heading);
}
