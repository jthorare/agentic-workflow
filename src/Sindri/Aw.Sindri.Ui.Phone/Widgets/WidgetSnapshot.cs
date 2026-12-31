using Aw.Redaction;

namespace Aw.Sindri.Ui.Phone.Widgets;

/// <summary>
/// Canonical credential-free snapshot shared with WidgetKit via App Group storage. Carries D5 unredacted work titles scrubbed by
/// <see cref="IRedactor"/> (<see cref="Redactor.Default"/>), per-computer summaries, and the <see cref="AllComputersName"/> aggregate view.
/// </summary>
/// <param name="SchemaVersion">Snapshot schema version (<see cref="CurrentSchemaVersion"/>).</param>
/// <param name="AsOf">Monotonic UTC timestamp when the snapshot was produced.</param>
/// <param name="AllComputers">Aggregate urgent summary across all paired computers.</param>
/// <param name="Computers">Per-computer summaries.</param>
public sealed record WidgetSnapshot(
    int SchemaVersion,
    DateTimeOffset AsOf,
    WidgetComputerSummary AllComputers,
    IReadOnlyList<WidgetComputerSummary> Computers)
{
    /// <summary>Current serialized schema version.</summary>
    public const int CurrentSchemaVersion = 1;

    /// <summary>Maximum items stored per section per computer (agent default).</summary>
    public const int MaxItemsPerSection = 5;

    /// <summary>Maximum UTF-8 byte size for serialized snapshots on both read and write (64 KB, agent default).</summary>
    public const int MaxSnapshotBytes = 64 * 1024;

    /// <summary>Synthetic computer id representing the cross-computer aggregate view.</summary>
    public const string AllComputersId = "__all__";

    /// <summary>Display label for the cross-computer aggregate mode.</summary>
    public const string AllComputersName = "All Computers (Urgent)";

    private const string BlockedPlaceholder = "[REDACTED]";

    /// <summary>
    /// Builds a sanitized snapshot from per-computer summaries, scrubbing every title, subtitle, and computer name via <paramref name="redactor"/>,
    /// capping each section at <see cref="MaxItemsPerSection"/>, and computing the <see cref="AllComputersName"/> aggregate.
    /// </summary>
    /// <param name="asOf">Monotonic UTC snapshot timestamp.</param>
    /// <param name="computers">Per-computer summaries.</param>
    /// <param name="redactor">Redactor to scrub secrets; defaults to <see cref="Redactor.Default"/>.</param>
    /// <returns>The sanitized snapshot.</returns>
    public static WidgetSnapshot Build(DateTimeOffset asOf, IReadOnlyList<WidgetComputerSummary> computers, IRedactor? redactor = null)
    {
        ArgumentNullException.ThrowIfNull(computers);
        var scrubber = redactor ?? Redactor.Default;
        var cleanComputers = computers.Select(c => CleanComputer(c, scrubber, MaxItemsPerSection)).ToList();
        var aggregate = BuildAggregate(cleanComputers, MaxItemsPerSection);
        return new WidgetSnapshot(CurrentSchemaVersion, asOf.ToUniversalTime(), aggregate, cleanComputers);
    }

    /// <summary>Re-sanitizes an existing snapshot with <paramref name="redactor"/> and recomputes its aggregate summary.</summary>
    /// <param name="snapshot">The snapshot to sanitize.</param>
    /// <param name="redactor">Redactor to scrub secrets; defaults to <see cref="Redactor.Default"/>.</param>
    /// <returns>A sanitized snapshot.</returns>
    public static WidgetSnapshot Sanitize(WidgetSnapshot snapshot, IRedactor? redactor = null)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        return Build(snapshot.AsOf, snapshot.Computers, redactor);
    }

    internal static WidgetSnapshot Trim(WidgetSnapshot snapshot, int maxItems, int maxTitleChars, bool dropSubtitles)
    {
        var trimmedComputers = snapshot.Computers
            .Select(c => c with
            {
                NeedsYou = TrimItems(c.NeedsYou, maxItems, maxTitleChars, dropSubtitles),
                Reviews = TrimItems(c.Reviews, maxItems, maxTitleChars, dropSubtitles),
                Boards = TrimItems(c.Boards, maxItems, maxTitleChars, dropSubtitles),
            })
            .ToList();
        return snapshot with
        {
            Computers = trimmedComputers,
            AllComputers = BuildAggregate(trimmedComputers, maxItems),
        };
    }

    private static WidgetComputerSummary CleanComputer(WidgetComputerSummary raw, IRedactor redactor, int maxItems)
    {
        var name = Scrub(raw.ComputerName, redactor);
        return new WidgetComputerSummary(
            raw.ComputerId,
            name,
            Math.Max(0, raw.NeedsYouCount),
            Math.Max(0, raw.ReviewsWaitingCount),
            Math.Max(0, raw.ActiveBoardsCount),
            CleanItems(raw.NeedsYou, raw.ComputerId, name, redactor, maxItems),
            CleanItems(raw.Reviews, raw.ComputerId, name, redactor, maxItems),
            CleanItems(raw.Boards, raw.ComputerId, name, redactor, maxItems),
            raw.IsOnline);
    }

    private static List<WidgetItemSummary> CleanItems(
        IReadOnlyList<WidgetItemSummary>? items,
        string computerId,
        string computerName,
        IRedactor redactor,
        int maxItems)
    {
        if (items is null || items.Count == 0 || maxItems <= 0)
        {
            return [];
        }

        return [.. items.Take(maxItems).Select(item => new WidgetItemSummary(
            item.Id,
            Scrub(item.Title, redactor),
            item.Subtitle is null ? null : Scrub(item.Subtitle, redactor),
            item.Urgency,
            item.HighRisk,
            string.IsNullOrWhiteSpace(item.ComputerId) ? computerId : item.ComputerId,
            string.IsNullOrWhiteSpace(item.ComputerName) ? computerName : Scrub(item.ComputerName, redactor)))];
    }

    private static WidgetComputerSummary BuildAggregate(IReadOnlyList<WidgetComputerSummary> computers, int maxItems)
    {
        var urgentNeedsYou = computers
            .SelectMany(static c => c.NeedsYou)
            .OrderByDescending(static i => i.HighRisk)
            .ThenByDescending(static i => string.Equals(i.Urgency, "pulse", StringComparison.OrdinalIgnoreCase))
            .Take(maxItems)
            .ToList();
        var reviews = computers.SelectMany(static c => c.Reviews).Take(maxItems).ToList();
        var boards = computers.SelectMany(static c => c.Boards).Take(maxItems).ToList();
        return new WidgetComputerSummary(
            AllComputersId,
            AllComputersName,
            computers.Sum(static c => c.NeedsYouCount),
            computers.Sum(static c => c.ReviewsWaitingCount),
            computers.Sum(static c => c.ActiveBoardsCount),
            urgentNeedsYou,
            reviews,
            boards,
            computers.Any(static c => c.IsOnline));
    }

    private static List<WidgetItemSummary> TrimItems(IReadOnlyList<WidgetItemSummary> items, int maxItems, int maxTitleChars, bool dropSubtitles) =>
        [.. items.Take(maxItems).Select(i => i with
        {
            Title = i.Title.Length > maxTitleChars ? i.Title[..maxTitleChars] : i.Title,
            Subtitle = dropSubtitles ? null : i.Subtitle,
        })];

    private static string Scrub(string? text, IRedactor redactor)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return string.Empty;
        }

        var result = redactor.Scrub(text);
        var safe = result.Outcome == ScrubOutcome.Blocked ? BlockedPlaceholder : result.Text;
        return string.Join(' ', safe.Split(['\r', '\n', '\t'], StringSplitOptions.RemoveEmptyEntries)).Trim();
    }
}
