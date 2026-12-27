using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.NeedsYou;

namespace Aw.Sindri.Core.WaitingNotices;

/// <summary>
/// When to tell the owner that something waits (issue 3026, design number 15). It says nothing of how: the desk banner and the phone ask the same rule.
/// Only a row that blocks work counts, once it has waited <see cref="Delay"/>; <see cref="IWaitingMarks"/> makes each one told once.
/// </summary>
public static class WaitingRule
{
    /// <summary>How long a row waits before it is told. An answer within it is silent.</summary>
    public static TimeSpan Delay { get; } = TimeSpan.FromSeconds(20);

    /// <summary>The blocking rows that have waited long enough.</summary>
    /// <param name="rows">The Needs You rows.</param>
    /// <param name="now">The time now.</param>
    /// <returns>The rows, in the order given.</returns>
    public static IReadOnlyList<NeedsYouRow> Due(IEnumerable<NeedsYouRow> rows, DateTimeOffset now) =>
        [.. rows.Where(r => Blocks(r.Kind) && now - r.Since >= Delay)];

    /// <summary>One time a row waits: the same row asked again waits anew.</summary>
    /// <param name="row">The row.</param>
    /// <returns>The mark that says it was told.</returns>
    public static string Mark(NeedsYouRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{row.Id.Value}@{row.Since.UtcTicks}");
    }

    /// <summary>The mark of a card whose agent asks: a new ask is a new wait.</summary>
    /// <param name="card">The card.</param>
    /// <param name="since">When the agent began to ask.</param>
    /// <returns>The mark.</returns>
    public static string Mark(BoardCardId card, DateTimeOffset since) =>
        string.Create(System.Globalization.CultureInfo.InvariantCulture, $"card:{card.Value}@{since.UtcTicks}");

    // work stands still until the person answers these; a failed run or a note blocks nothing
    private static bool Blocks(NeedsYouKind kind) => kind is NeedsYouKind.Question or NeedsYouKind.Decision;
}
