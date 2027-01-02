using System.Text.RegularExpressions;
using Aw.Kernel;
using Aw.Sindri.Core.CardContracts;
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
/// the body starts with what the agent said, and a click opens the card while it is still shown on an active board. Notices whose card is gone keep their stored text and run link.
/// </summary>
internal static partial class CardNoticeRows
{
    private const int TitleMax = 120;
    private const int ReasonMax = 300;
    private const int PointLookupLimit = 2;
    private const string NotifyPrefix = "workflow-notify:";
    private const string NothingToDoSuffix = ": nothing to do";
    private const string ExpiredPrefix = "No answer for ";
    private const string ExpiredSuffix = " in one day. Nothing was built. Start a new plan run.";
    private static readonly HashSet<string> _boardPipelineSlugs = new(["board-plan-build", "board-project-stage", "board-pr-follow-up"], StringComparer.Ordinal);

    /// <summary>Rewrites card-bound workflow notice rows in place using bounded O(1) view reads regardless of notice count.</summary>
    /// <param name="rows">The rows about to be served.</param>
    /// <param name="views">Reads the board cards, boards, and workflow runs.</param>
    /// <param name="scrubber">Scrubs the card's title and rewritten body.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The rows, with card-bound notices enriched.</returns>
    public static async ValueTask<Result<List<NeedsYouRow>>> Join(List<NeedsYouRow> rows, IViewReader views, ITextScrubber scrubber, CancellationToken cancellationToken)
    {
        var targets = NotifyIndices(rows);
        if (targets is null)
        {
            return rows;
        }

        var listedCards = await views.List<BoardCardRow>(ViewNames.BoardCards, cancellationToken).ConfigureAwait(false);
        if (listedCards.IsError || listedCards.Value.Count == 0)
        {
            return listedCards.IsError ? listedCards.Error : rows;
        }

        var listedBoards = await views.List<BoardRow>(ViewNames.Boards, cancellationToken).ConfigureAwait(false);
        if (listedBoards.IsError)
        {
            return listedBoards.Error;
        }

        var runs = await LoadRuns(rows, targets, views, cancellationToken).ConfigureAwait(false);
        if (runs.IsError)
        {
            return runs.Error;
        }

        var context = new NoticeContext(listedCards.Value.ToDictionary(static c => c.Id), listedBoards.Value.ToDictionary(static b => b.Id), runs.Value);
        Apply(rows, targets, context, scrubber);
        return rows;
    }

    private static List<int>? NotifyIndices(List<NeedsYouRow> rows)
    {
        List<int>? targets = null;
        for (var i = 0; i < rows.Count; i++)
        {
            if (rows[i].Kind == NeedsYouKind.WorkflowNotify && rows[i].Id.Value.StartsWith(NotifyPrefix, StringComparison.Ordinal))
            {
                targets ??= [];
                targets.Add(i);
            }
        }

        return targets;
    }

    private static void Apply(List<NeedsYouRow> rows, List<int> targets, NoticeContext context, ITextScrubber scrubber)
    {
        foreach (var index in targets)
        {
            var row = rows[index];
            if (CardIdOf(row, context.Runs) is { } id && context.Cards.TryGetValue(id, out var found))
            {
                rows[index] = Format(row, found, context.Boards, scrubber);
            }
        }
    }

    private sealed record NoticeContext(Dictionary<BoardCardId, BoardCardRow> Cards, Dictionary<BoardId, BoardRow> Boards, Dictionary<string, WorkflowRunRow> Runs);

    // Use point lookups for 1–2 distinct runs to avoid scanning the full workflow-runs table, and one List query for 3+ distinct runs to avoid N+1 SQLite sessions.
    private static async ValueTask<Result<Dictionary<string, WorkflowRunRow>>> LoadRuns(List<NeedsYouRow> rows, List<int> targets, IViewReader views, CancellationToken cancellationToken)
    {
        var needed = new HashSet<string>(StringComparer.Ordinal);
        foreach (var index in targets)
        {
            if (RunIdOf(rows[index]) is { } runId)
            {
                _ = needed.Add(runId.Value);
            }
        }

        if (needed.Count == 0)
        {
            return new Dictionary<string, WorkflowRunRow>(StringComparer.Ordinal);
        }

        return needed.Count <= PointLookupLimit
            ? await LoadRunsById(needed, views, cancellationToken).ConfigureAwait(false)
            : await LoadRunsBatch(needed, views, cancellationToken).ConfigureAwait(false);
    }

    private static async ValueTask<Result<Dictionary<string, WorkflowRunRow>>> LoadRunsById(HashSet<string> needed, IViewReader views, CancellationToken cancellationToken)
    {
        var map = new Dictionary<string, WorkflowRunRow>(StringComparer.Ordinal);
        foreach (var id in needed)
        {
            var read = await views.Get<WorkflowRunRow>(ViewNames.WorkflowRuns, id, cancellationToken).ConfigureAwait(false);
            if (read.IsError)
            {
                return read.Error;
            }

            if (read.Value is { } found)
            {
                map[id] = found;
            }
        }

        return map;
    }

    private static async ValueTask<Result<Dictionary<string, WorkflowRunRow>>> LoadRunsBatch(HashSet<string> needed, IViewReader views, CancellationToken cancellationToken)
    {
        var all = await views.List<WorkflowRunRow>(ViewNames.WorkflowRuns, cancellationToken).ConfigureAwait(false);
        if (all.IsError)
        {
            return all.Error;
        }

        var map = new Dictionary<string, WorkflowRunRow>(StringComparer.Ordinal);
        foreach (var run in all.Value)
        {
            if (needed.Contains(run.Id.Value))
            {
                map[run.Id.Value] = run;
            }
        }

        return map;
    }

    private static WorkflowRunId? RunIdOf(NeedsYouRow row) =>
        row.Subject.Kind == SubjectKind.WorkflowRun && NeedsYouRows.TryWorkflowRun(row.Subject.Id, out var runId)
            ? runId
            : null;

    private static BoardCardId? CardIdOf(NeedsYouRow row, Dictionary<string, WorkflowRunRow> runs)
    {
        if (RunIdOf(row) is { } runId
            && runs.TryGetValue(runId.Value, out var run)
            && (CardBoundRun.CardOf(run.Trigger) ?? RunSubject.CardOf(run.Trigger)) is { } fromRun)
        {
            return fromRun;
        }

        return CardIdFromTitle(row.Title);
    }

    private static NeedsYouRow Format(NeedsYouRow row, BoardCardRow card, Dictionary<BoardId, BoardRow> boards, ITextScrubber scrubber)
    {
        var name = BoardCardNames.Numbered(card.IssueKey, card.Title);
        var plain = SafeText.Clean(scrubber, card.Title, TitleMax);
        var title = SafeText.Clean(scrubber, RewriteTitle(row, card, name, plain), TitleMax);
        var reason = SafeText.Clean(scrubber, RewriteReason(row.Reason), ReasonMax);
        var open = IsShownOnBoard(card, boards)
            ? new NeedsYouOpen(NeedsYouRoutes.Card(card.Board, card.Id), "Open the card")
            : row.Open;
        return row with { Title = title, Reason = reason, Open = open };
    }

    private static bool IsShownOnBoard(BoardCardRow card, Dictionary<BoardId, BoardRow> boards) =>
        card is { Archived: false, Removed: false }
        && boards.TryGetValue(card.Board, out var board)
        && !board.Archived
        && board.Shows(card.Id);

    private static string RewriteTitle(NeedsYouRow row, BoardCardRow card, string cardName, string plain) =>
        RewriteLegacyTitle(row.Title, card.Id.Value, cardName)
        ?? (SlugOf(RunIdOf(row)) is { } slug && _boardPipelineSlugs.Contains(slug)
            ? RewritePipelineTitle(row.Title, slug, NodeOf(row.Id.Value), cardName, plain)
            : RewriteCustomTitle(row.Title, card.Title, cardName, plain));

    private static string? SlugOf(WorkflowRunId? runId) =>
        runId is { Value: var id } && id.IndexOf('@', StringComparison.Ordinal) is > 0 and var at ? id[..at] : null;

    private static string? RewriteLegacyTitle(string title, string cardId, string cardName)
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

        return title.Contains(cardId, StringComparison.Ordinal)
            ? title
                .Replace("Card " + cardId, cardName, StringComparison.Ordinal)
                .Replace("card " + cardId, cardName, StringComparison.Ordinal)
                .Replace(cardId, cardName, StringComparison.Ordinal)
            : null;
    }

    private static string RewritePipelineTitle(string title, string slug, string? node, string cardName, string plain) => (slug, node) switch
    {
        ("board-plan-build", "idle") => cardName + NothingToDoSuffix,
        ("board-plan-build", "expired") => ExpiredPrefix + cardName + ExpiredSuffix,
        (_, "tell") => cardName,
        _ => string.Equals(title, plain, StringComparison.Ordinal) ? cardName : title,
    };

    private static string RewriteCustomTitle(string title, string rawCardTitle, string cardName, string plain) =>
        string.Equals(title, plain, StringComparison.Ordinal) || string.Equals(title, rawCardTitle, StringComparison.Ordinal)
            ? cardName
            : title;

    // workflow-notify:<slug>@<rev>:<occ>:<node>[:<item>] -> <node>
    private static string? NodeOf(string rowId)
    {
        var rest = rowId.AsSpan(NotifyPrefix.Length);
        var colon1 = rest.IndexOf(':');
        if (colon1 < 0)
        {
            return null;
        }

        var afterOcc = rest[(colon1 + 1)..];
        var colon2 = afterOcc.IndexOf(':');
        if (colon2 < 0)
        {
            return null;
        }

        var nodePart = afterOcc[(colon2 + 1)..];
        var colon3 = nodePart.IndexOf(':');
        var node = colon3 < 0 ? nodePart : nodePart[..colon3];
        return node.Length > 0 ? node.ToString() : null;
    }

    private static string RewriteReason(string reason)
    {
        if (LegacyLead.Match(reason) is not { Success: true } match)
        {
            return reason;
        }

        var summary = match.Groups["rest"].Value.Trim();
        return summary.Length == 0
            ? reason
            : summary.EndsWith('\u2026')
                ? summary
                : $"{summary} / {match.Groups["branch"].Value} {match.Groups["commit"].Value}";
    }

    private static BoardCardId? CardIdFromTitle(string title) =>
        LegacyCardId.Match(title) is { Success: true } match && BoardCardId.TryFrom(match.Groups["id"].Value, out var id) ? id : null;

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
