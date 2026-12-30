using System.Text.RegularExpressions;
using Aw.Kernel;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.NeedsYou;
using Aw.Sindri.Core.OpenTargets;
using Aw.Sindri.Core.Text;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.GetNeedsYou;

/// <summary>
/// Joins each card-bound workflow notice on Home to its board card at read time (issue 7235): the title names the card (with its issue number when it has one),
/// the body starts with what the agent said, and a click opens the card while it is still on a board. Notices whose card is gone keep their stored text and run link.
/// </summary>
internal static partial class CardNoticeRows
{
    private const int TitleMax = 120;
    private const int ReasonMax = 300;
    private const string NotifyPrefix = "workflow-notify:";
    private const string ExpiredPrefix = "No answer for ";

    /// <summary>Rewrites card-bound workflow notice rows in place.</summary>
    /// <param name="rows">The rows about to be served.</param>
    /// <param name="views">Reads the workflow runs and board cards.</param>
    /// <param name="scrubber">Scrubs the card's title and rewritten body.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The rows, with card-bound notices enriched.</returns>
    public static async ValueTask<Result<List<NeedsYouRow>>> Join(List<NeedsYouRow> rows, IViewReader views, ITextScrubber scrubber, CancellationToken cancellationToken)
    {
        Dictionary<string, WorkflowRunRow?>? runs = null;
        Dictionary<BoardCardId, BoardCardRow?>? cards = null;

        for (var i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            if (row.Kind != NeedsYouKind.WorkflowNotify || !row.Id.Value.StartsWith(NotifyPrefix, StringComparison.Ordinal))
            {
                continue;
            }

            runs ??= new Dictionary<string, WorkflowRunRow?>(StringComparer.Ordinal);
            var cardId = await CardIdOf(row, views, runs, cancellationToken).ConfigureAwait(false);
            if (cardId.IsError)
            {
                return cardId.Error;
            }

            if (cardId.Value is not { } id)
            {
                continue;
            }

            cards ??= [];
            var card = await CardOf(id, views, cards, cancellationToken).ConfigureAwait(false);
            if (card.IsError)
            {
                return card.Error;
            }

            if (card.Value is not { } found)
            {
                continue;   // card is gone: keep the notice's stored text and its run link
            }

            rows[i] = Format(row, found, scrubber);
        }

        return rows;
    }

    private static async ValueTask<Result<BoardCardId?>> CardIdOf(NeedsYouRow row, IViewReader views, Dictionary<string, WorkflowRunRow?> runs, CancellationToken cancellationToken)
    {
        if (row.Subject.Kind == SubjectKind.WorkflowRun && WorkflowRunId.TryFrom(row.Subject.Id.Value.Replace('.', '@'), out var runId))
        {
            if (!runs.TryGetValue(runId.Value, out var run))
            {
                var read = await views.Get<WorkflowRunRow>(ViewNames.WorkflowRuns, runId.Value, cancellationToken).ConfigureAwait(false);
                if (read.IsError)
                {
                    return read.Error;
                }

                run = read.Value;
                runs[runId.Value] = run;
            }

            if (run is not null && (CardBoundRun.CardOf(run.Trigger) ?? RunSubject.CardOf(run.Trigger)) is { } fromRun)
            {
                return (BoardCardId?)fromRun;
            }
        }

        return CardIdFromTitle(row.Title);
    }

    private static async ValueTask<Result<BoardCardRow?>> CardOf(BoardCardId id, IViewReader views, Dictionary<BoardCardId, BoardCardRow?> cards, CancellationToken cancellationToken)
    {
        if (cards.TryGetValue(id, out var cached))
        {
            return cached;
        }

        var read = await views.Get<BoardCardRow>(ViewNames.BoardCards, id.Value, cancellationToken).ConfigureAwait(false);
        if (read.IsError)
        {
            return read.Error;
        }

        cards[id] = read.Value;
        return read.Value;
    }

    private static NeedsYouRow Format(NeedsYouRow row, BoardCardRow card, ITextScrubber scrubber)
    {
        var name = BoardCardNames.Numbered(card.IssueKey, card.Title);
        var title = SafeText.Clean(scrubber, RewriteTitle(row.Title, card, name, scrubber), TitleMax);
        var reason = SafeText.Clean(scrubber, RewriteReason(row.Reason), ReasonMax);
        var open = card is { Archived: false, Removed: false }
            ? new NeedsYouOpen(NeedsYouRoutes.Card(card.Board, card.Id), "Open the card")
            : row.Open;
        return row with { Title = title, Reason = reason, Open = open };
    }

    private static string RewriteTitle(string title, BoardCardRow card, string cardName, ITextScrubber scrubber)
    {
        if (LegacyReport.IsMatch(title))
        {
            return cardName;
        }

        if (LegacyIdle.Match(title) is { Success: true } idle)
        {
            return cardName + idle.Groups["rest"].Value;
        }

        if (LegacyExpired.Match(title) is { Success: true } expired)
        {
            return ExpiredPrefix + cardName + expired.Groups["rest"].Value;
        }

        if (title.Contains(card.Id.Value, StringComparison.Ordinal))
        {
            return title
                .Replace("Card " + card.Id.Value, cardName, StringComparison.Ordinal)
                .Replace("card " + card.Id.Value, cardName, StringComparison.Ordinal)
                .Replace(card.Id.Value, cardName, StringComparison.Ordinal);
        }

        var plain = SafeText.Clean(scrubber, card.Title, TitleMax);
        if (string.Equals(title, plain, StringComparison.Ordinal) || string.Equals(title, card.Title, StringComparison.Ordinal))
        {
            return cardName;
        }

        if (SuffixAfter(title, plain, card.Title, prefix: string.Empty, separator: ":") is { } idleRest)
        {
            return cardName + idleRest;
        }

        return SuffixAfter(title, plain, card.Title, prefix: ExpiredPrefix, separator: " ") is { } expiredRest
            ? ExpiredPrefix + cardName + expiredRest
            : title;
    }

    private static string? SuffixAfter(string title, string plain, string raw, string prefix, string separator)
    {
        foreach (var candidate in new[] { plain, raw })
        {
            var head = prefix + candidate;
            if (candidate.Length > 0 && title.StartsWith(head + separator, StringComparison.Ordinal))
            {
                return title[head.Length..];
            }
        }

        return null;
    }

    private static string RewriteReason(string reason)
    {
        var match = LegacyLead.Match(reason);
        if (!match.Success)
        {
            return reason;
        }

        var summary = match.Groups["rest"].Value.Trim();
        if (summary.Length == 0)
        {
            return reason;
        }

        return summary.EndsWith('\u2026')
            ? summary
            : $"{summary} / {match.Groups["branch"].Value} {match.Groups["commit"].Value}";
    }

    private static BoardCardId? CardIdFromTitle(string title)
    {
        var match = LegacyCardId.Match(title);
        return match.Success && BoardCardId.TryFrom(match.Groups["id"].Value, out var id) ? id : null;
    }

    [GeneratedRegex(@"^Card\s+(?<id>[A-Za-z0-9][A-Za-z0-9._:-]{0,127})\s+v\d+\s*\u2022\s*", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture | RegexOptions.NonBacktracking)]
    private static partial Regex LegacyReport { get; }

    [GeneratedRegex(@"^Card\s+(?<id>[A-Za-z0-9][A-Za-z0-9._:-]{0,127})\s+v\d+(?<rest>:\s*.*)$", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture | RegexOptions.NonBacktracking)]
    private static partial Regex LegacyIdle { get; }

    [GeneratedRegex(@"^No answer for card\s+(?<id>[A-Za-z0-9][A-Za-z0-9._:-]{0,127})\s+v\d+(?<rest>\s+.*)$", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture | RegexOptions.NonBacktracking)]
    private static partial Regex LegacyExpired { get; }

    [GeneratedRegex(@"^(?:No answer for )?[Cc]ard\s+(?<id>[A-Za-z0-9][A-Za-z0-9._:-]{0,127})\s+v\d+(?:\s*\u2022\s*|\s*:|\s+in\b)", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture | RegexOptions.NonBacktracking)]
    private static partial Regex LegacyCardId { get; }

    [GeneratedRegex(@"^(?<branch>\S+)\s+(?<commit>[0-9a-fA-F]{7,40})\s+\u2014\s+(?<rest>.+)$", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture | RegexOptions.NonBacktracking)]
    private static partial Regex LegacyLead { get; }
}
