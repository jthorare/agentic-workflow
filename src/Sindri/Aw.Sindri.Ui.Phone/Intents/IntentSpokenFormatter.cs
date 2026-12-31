using System.Globalization;
using Aw.Redaction;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.Api.Reviews;

namespace Aw.Sindri.Ui.Phone.Intents;

/// <summary>
/// Formats natural D5 unredacted spoken answers and visual card snippets for headless intents, scrubbing every text field through tier-0
/// <see cref="IRedactor"/> (<see cref="Redactor.Default"/>) before truncating so credentials never leak.
/// </summary>
public sealed class IntentSpokenFormatter(IRedactor? redactor = null)
{
    /// <summary>Maximum spoken sentence length (agent default).</summary>
    public const int MaxSpokenChars = 280;

    /// <summary>Maximum visual card snippet items returned per response (agent default).</summary>
    public const int MaxItems = 5;

    private const string BlockedPlaceholder = "[REDACTED]";
    private readonly IRedactor _redactor = redactor ?? Redactor.Default;

    /// <summary>Scrubs <paramref name="text"/> through <see cref="IRedactor"/> and collapses line breaks into single spaces.</summary>
    /// <param name="text">The raw text to scrub.</param>
    /// <returns>The scrubbed single-line text.</returns>
    public string Scrub(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return string.Empty;
        }

        var result = _redactor.Scrub(text);
        var safe = result.Outcome == ScrubOutcome.Blocked ? BlockedPlaceholder : result.Text;
        return string.Join(' ', safe.Split(['\r', '\n', '\t'], StringSplitOptions.RemoveEmptyEntries)).Trim();
    }

    /// <summary>Truncates already-scrubbed text cleanly to <paramref name="maxChars"/> characters.</summary>
    /// <param name="text">The scrubbed text.</param>
    /// <param name="maxChars">The maximum length.</param>
    /// <returns>The bounded string.</returns>
    public static string TruncateText(string text, int maxChars = MaxSpokenChars)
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
    public string WhereSuffix(string computerName, bool multiComputer, bool alwaysInclude = false)
    {
        var name = Scrub(computerName);
        return name.Length > 0 && (multiComputer || alwaysInclude) ? $" on {name}" : string.Empty;
    }

    /// <summary>Formats a CheckNeedsYou response from live Needs You rows.</summary>
    internal IntentResponse FormatNeedsYou(IReadOnlyList<NeedsYouRowView> rows, string computerId, string computerName, bool multiComputer)
    {
        var name = Scrub(computerName);
        if (rows.Count == 0)
        {
            var empty = TruncateText($"No items waiting{WhereSuffix(name, multiComputer, alwaysInclude: true)}.");
            return new IntentResponse(Ok: true, empty) { ComputerId = computerId, ComputerName = name, Items = [] };
        }

        var snippets = rows.Take(MaxItems).Select(r => new IntentSnippetItem(r.Id, Scrub(r.Title), Scrub(r.Reason), r.HighRisk == false ? "low-risk" : "high-risk")).ToList();
        var countWord = rows.Count == 1 ? "1 item waiting" : $"{rows.Count.ToString(CultureInfo.InvariantCulture)} items waiting";
        var summary = JoinTitles(snippets);
        var spoken = TruncateText($"{countWord}{WhereSuffix(name, multiComputer)}: {summary}.");
        return new IntentResponse(Ok: true, spoken) { ComputerId = computerId, ComputerName = name, Items = snippets };
    }

    /// <summary>Formats a CheckReviews response from live review rows waiting on the owner.</summary>
    internal IntentResponse FormatReviews(ReviewList list, string computerId, string computerName, bool multiComputer)
    {
        var name = Scrub(computerName);
        var waiting = list.Groups
            .Where(static g => string.Equals(g.Kind, "waiting", StringComparison.OrdinalIgnoreCase))
            .SelectMany(static g => g.Sections)
            .SelectMany(static s => s.Rows)
            .ToList();
        if (waiting.Count == 0)
        {
            var empty = TruncateText($"No PRs waiting for review{WhereSuffix(name, multiComputer, alwaysInclude: true)}.");
            return new IntentResponse(Ok: true, empty) { ComputerId = computerId, ComputerName = name, Items = [] };
        }

        var snippets = waiting.Take(MaxItems)
            .Select(r => new IntentSnippetItem($"{r.Repo}#{r.Number.ToString(CultureInfo.InvariantCulture)}", Scrub(r.Title), Scrub(r.Repo), r.Ci))
            .ToList();
        var countWord = waiting.Count == 1 ? "1 PR waiting for review" : $"{waiting.Count.ToString(CultureInfo.InvariantCulture)} PRs waiting for review";
        var spoken = TruncateText($"{countWord}{WhereSuffix(name, multiComputer)}: {JoinTitles(snippets)}.");
        return new IntentResponse(Ok: true, spoken) { ComputerId = computerId, ComputerName = name, Items = snippets };
    }

    /// <summary>Formats a CheckBoardStatus summary for one board.</summary>
    internal IntentResponse FormatBoardStatus(ComposedBoardView composed, string computerId, string computerName, bool multiComputer)
    {
        var mac = Scrub(computerName);
        var boardName = Scrub(composed.Board.Name);
        var cards = composed.Cards ?? [];
        if (cards.Count == 0)
        {
            var empty = TruncateText($"No active cards on {boardName}{WhereSuffix(mac, multiComputer, alwaysInclude: true)}.");
            return new IntentResponse(Ok: true, empty) { ComputerId = computerId, ComputerName = mac, Items = [] };
        }

        var snippets = cards.Take(MaxItems)
            .Select(c => new IntentSnippetItem(c.Card.Id, Scrub(c.Card.Title), Scrub(c.Card.Column), c.Status is null ? null : Scrub(c.Status.Word)))
            .ToList();
        var countWord = cards.Count == 1 ? "1 active card" : $"{cards.Count.ToString(CultureInfo.InvariantCulture)} active cards";
        var spoken = TruncateText($"{boardName}{WhereSuffix(mac, multiComputer)} has {countWord}: {JoinTitles(snippets)}.");
        return new IntentResponse(Ok: true, spoken) { ComputerId = computerId, ComputerName = mac, Items = snippets };
    }

    /// <summary>Formats a board list summary when no specific board was named.</summary>
    internal IntentResponse FormatBoardList(IReadOnlyList<BoardRowView> boards, string computerId, string computerName, bool multiComputer)
    {
        var mac = Scrub(computerName);
        if (boards.Count == 0)
        {
            var empty = TruncateText($"No boards found{WhereSuffix(mac, multiComputer, alwaysInclude: true)}.");
            return new IntentResponse(Ok: true, empty) { ComputerId = computerId, ComputerName = mac, Items = [] };
        }

        var snippets = boards.Take(MaxItems).Select(b => new IntentSnippetItem(b.Id, Scrub(b.Name), b.Repo is null ? null : Scrub(b.Repo))).ToList();
        var countWord = boards.Count == 1 ? "1 board" : $"{boards.Count.ToString(CultureInfo.InvariantCulture)} boards";
        var spoken = TruncateText($"{countWord}{WhereSuffix(mac, multiComputer)}: {JoinTitles(snippets)}.");
        return new IntentResponse(Ok: true, spoken) { ComputerId = computerId, ComputerName = mac, Items = snippets };
    }

    private static string JoinTitles(IReadOnlyList<IntentSnippetItem> snippets) =>
        string.Join(", ", snippets.Select(static s => s.Title).Where(static t => t.Length > 0));
}
