using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Aw.Kernel;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Boards;

/// <summary>
/// Pure domain rules for board column-to-workflow bindings (issue 5248):
/// validates columns/events/destinations, refuses self-trigger loops (`SND-BOARD-008`), pins approved spec hashes (`SND-BOARD-009`),
/// enforces `hands_off` (`SND-BOARD-003`) and paused/disabled states, renders mapped inputs, and computes deterministic transition+binding-revision dedupe keys.
/// </summary>
public static class BoardBindingRules
{
    /// <summary>Triggers when a card enters the bound column.</summary>
    public const string EventEnter = "enter";

    /// <summary>Triggers when a card exits the bound column.</summary>
    public const string EventExit = "exit";

    /// <summary>Triggers on an explicit owner/board action while the card sits in the bound column.</summary>
    public const string EventAction = "action";

    private static readonly string[] _events = [EventEnter, EventExit, EventAction];

    /// <summary>Builds a deterministic typed binding id when a caller creates a new binding.</summary>
    /// <param name="board">The board id.</param>
    /// <param name="column">The column name.</param>
    /// <param name="eventKind">The event kind.</param>
    /// <param name="workflowSlug">The target workflow slug.</param>
    /// <param name="actionName">Optional action name.</param>
    /// <returns>A typed binding id ('bnd_' and 16 hex chars).</returns>
    public static BoardBindingId IdFor(BoardId board, string column, string eventKind, string workflowSlug, string? actionName = null)
    {
        var raw = $"{board.Value}\n{column.Trim().ToLowerInvariant()}\n{eventKind.Trim().ToLowerInvariant()}\n{workflowSlug.Trim().ToLowerInvariant()}\n{actionName?.Trim().ToLowerInvariant()}";
        return BoardBindingId.From("bnd_" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(raw)))[..16]);
    }

    /// <summary>Validates a binding draft against its board's columns and checks for self-trigger loops.</summary>
    /// <param name="board">The board.</param>
    /// <param name="draft">The candidate binding fields.</param>
    /// <returns>Normalized `(Column, Event, OutcomeDestination)` or an error.</returns>
    public static Result<(string Column, string Event, string? OutcomeDestination)> Validate(BoardRow board, BoardBindingDraft draft)
    {
        ArgumentNullException.ThrowIfNull(board);
        ArgumentNullException.ThrowIfNull(draft);
        var normalizedEvent = draft.Event?.Trim().ToLowerInvariant() ?? string.Empty;
        if (ValidateEvent(normalizedEvent, draft) is { } badEvent)
        {
            return badEvent;
        }

        var matchedColumn = BoardCardRules.Column(board.Columns, draft.Column);
        if (matchedColumn is null)
        {
            return SindriErrors.InvalidInput.With($"the board {board.Id.Value} has no column '{draft.Column}' (its columns: {string.Join(", ", board.Columns)})");
        }

        var destination = ValidateDestination(board, matchedColumn, normalizedEvent, draft.OutcomeDestination);
        return destination.IsError ? destination.Error : (matchedColumn, normalizedEvent, destination.Value);
    }

    /// <summary>Evaluates whether <paramref name="binding"/> should dispatch for a card transition and renders mapped inputs.</summary>
    /// <param name="binding">The binding row.</param>
    /// <param name="card">The fresh card row.</param>
    /// <param name="board">The board row.</param>
    /// <param name="transition">The card transition or explicit action.</param>
    /// <param name="workflowState">The live workflow record and active spec hash.</param>
    /// <returns>The dispatch decision.</returns>
    public static BoardBindingDecision Evaluate(
        BoardBindingRow binding,
        BoardCardRow card,
        BoardRow board,
        BoardBindingTransition transition,
        BoardBindingWorkflowState workflowState)
    {
        ArgumentNullException.ThrowIfNull(binding);
        ArgumentNullException.ThrowIfNull(card);
        ArgumentNullException.ThrowIfNull(board);
        ArgumentNullException.ThrowIfNull(transition);
        ArgumentNullException.ThrowIfNull(workflowState);

        if (GuardState(binding, card, transition) is { } blocked)
        {
            return blocked;
        }

        if (GuardPinned(binding, board, workflowState) is { } stale)
        {
            return stale;
        }

        var mapped = RenderInputs(binding, card, board);
        var key = DedupeKeyFor(binding, card, transition.Event, transition.RetryAttempt);
        return new(ShouldDispatch: true, Code: null, Reason: null, MappedInputs: mapped, DedupeKey: key);
    }

    /// <summary>Computes the deterministic ledger dedupe key for a card transition and binding revision.</summary>
    /// <param name="binding">The binding.</param>
    /// <param name="card">The card.</param>
    /// <param name="transitionEvent">The transition event.</param>
    /// <param name="retryAttempt">0 for initial dispatch; &gt; 0 for explicit retry.</param>
    /// <returns>The dedupe key.</returns>
    public static string DedupeKeyFor(BoardBindingRow binding, BoardCardRow card, string transitionEvent, int retryAttempt = 0)
    {
        ArgumentNullException.ThrowIfNull(binding);
        ArgumentNullException.ThrowIfNull(card);
        var baseKey = string.Create(CultureInfo.InvariantCulture, $"board.binding.dispatch:{binding.Id.Value}:r{binding.Revision}:{card.Id.Value}:v{card.Version}:{transitionEvent}:{binding.Column}");
        return retryAttempt > 0 ? string.Create(CultureInfo.InvariantCulture, $"{baseKey}:retry:{retryAttempt}") : baseKey;
    }

    /// <summary>Renders mapped inputs from <paramref name="binding"/> for a real or sample card.</summary>
    /// <param name="binding">The binding row.</param>
    /// <param name="card">The card row.</param>
    /// <param name="board">The board row.</param>
    /// <returns>Rendered key/value input dictionary.</returns>
    public static IReadOnlyDictionary<string, string> RenderInputs(BoardBindingRow binding, BoardCardRow card, BoardRow board)
    {
        ArgumentNullException.ThrowIfNull(binding);
        ArgumentNullException.ThrowIfNull(card);
        ArgumentNullException.ThrowIfNull(board);
        var rendered = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["cardId"] = card.Id.Value,
            ["boardId"] = board.Id.Value,
            ["version"] = card.Version.ToString(CultureInfo.InvariantCulture),
            ["bindingId"] = binding.Id.Value,
            ["bindingRevision"] = binding.Revision.ToString(CultureInfo.InvariantCulture),
        };
        if (binding.Repo is { Length: > 0 } repo)
        {
            rendered["repo"] = repo;
        }

        if (binding.OutcomeDestination is { Length: > 0 } dest)
        {
            rendered["outcomeDestination"] = dest;
        }

        if (binding.InputMap is null)
        {
            return rendered;
        }

        foreach (var (key, template) in binding.InputMap)
        {
            if (!string.IsNullOrWhiteSpace(key))
            {
                rendered[key] = Substitute(template ?? string.Empty, card, board);
            }
        }

        return rendered;
    }

    /// <summary>
    /// The circle of columns an enter binding would close (issue 5567): its outcome column leads, through the board's other active enter bindings, back to its own column, so with
    /// Auto-move on a card would go round and start a workflow at each stop. Paused and disabled bindings don't count; switching one back on checks again.
    /// </summary>
    /// <param name="bindings">The board's bindings.</param>
    /// <param name="self">The binding being saved or switched on; its stored row is left out.</param>
    /// <param name="column">Its column.</param>
    /// <param name="destination">Its outcome column.</param>
    /// <returns>The columns in order, starting and ending with <paramref name="column"/>; null when there is no circle.</returns>
    internal static IReadOnlyList<string>? Circle(IEnumerable<BoardBindingRow> bindings, BoardBindingId self, string column, string destination)
    {
        ArgumentNullException.ThrowIfNull(bindings);
        var next = bindings
            .Where(b => b.Id != self && b is { Paused: false, Disabled: false, Event: EventEnter, OutcomeDestination.Length: > 0 })
            .ToLookup(static b => b.Column, static b => b.OutcomeDestination ?? string.Empty, StringComparer.OrdinalIgnoreCase);
        var paths = new Queue<IReadOnlyList<string>>([[column, destination]]);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { destination };
        while (paths.TryDequeue(out var path))
        {
            if (string.Equals(path[^1], column, StringComparison.OrdinalIgnoreCase))
            {
                return path;
            }

            foreach (var to in next[path[^1]].Where(seen.Add))
            {
                paths.Enqueue([.. path, to]);
            }
        }

        return null;
    }

    private static Error? ValidateEvent(string normalizedEvent, BoardBindingDraft draft)
    {
        if (!_events.Contains(normalizedEvent, StringComparer.Ordinal))
        {
            return SindriErrors.InvalidInput.With($"binding event '{draft.Event}' must be one of: enter, exit, action");
        }

        if (string.Equals(normalizedEvent, EventAction, StringComparison.Ordinal) && string.IsNullOrWhiteSpace(draft.ActionName))
        {
            return SindriErrors.InvalidInput.With("an 'action' binding requires a non-empty actionName");
        }

        return string.IsNullOrWhiteSpace(draft.SpecHash) || !draft.SpecHash.StartsWith("sha256:", StringComparison.Ordinal)
            ? SindriErrors.InvalidInput.With("a board binding must pin an approved workflow spec hash ('sha256:...')")
            : null;
    }

    private static Result<string?> ValidateDestination(BoardRow board, string matchedColumn, string normalizedEvent, string? outcomeDestination)
    {
        if (string.IsNullOrWhiteSpace(outcomeDestination))
        {
            return Results.Success<string?>(value: null);
        }

        var matched = BoardCardRules.Column(board.Columns, outcomeDestination);
        if (matched is null)
        {
            return SindriErrors.InvalidInput.With($"outcome destination '{outcomeDestination}' is not a column on board {board.Id.Value}");
        }

        return string.Equals(normalizedEvent, EventEnter, StringComparison.Ordinal) && string.Equals(matched, matchedColumn, StringComparison.OrdinalIgnoreCase)
            ? SindriErrors.BoardBindingLoop.With($"entering '{matchedColumn}' cannot move back to '{matched}' without self-triggering in a loop")
            : Results.Success<string?>(matched);
    }

    private static BoardBindingDecision? GuardState(BoardBindingRow binding, BoardCardRow card, BoardBindingTransition transition)
    {
        if (binding.Disabled)
        {
            return new(ShouldDispatch: false, "disabled", $"Binding {binding.Id.Value} is disabled.");
        }

        if (binding.Paused)
        {
            return new(ShouldDispatch: false, "paused", $"Binding {binding.Id.Value} is paused.");
        }

        if (card.HandsOff)
        {
            return new(ShouldDispatch: false, SindriErrors.CardHandsOff.Code, $"Card {card.Id.Value} is hands-off; bound workflow skipped.");
        }

        if (!MatchesTransition(binding, card, transition))
        {
            return new(ShouldDispatch: false, "transition_mismatch", $"Transition '{transition.Event}' does not match binding {binding.Id.Value}.");
        }

        if (transition.OriginBinding is { } origin && origin == binding.Id)
        {
            return new(ShouldDispatch: false, SindriErrors.BoardBindingLoop.Code, $"Self-trigger loop refused: binding {binding.Id.Value} caused this move.");
        }

        return binding.Filter is { } filter && !MatchesFilter(filter, card)
            ? new(ShouldDispatch: false, "filter_mismatch", $"Card {card.Id.Value} does not match binding {binding.Id.Value}'s filter.")
            : null;
    }

    private static BoardBindingDecision? GuardPinned(BoardBindingRow binding, BoardRow board, BoardBindingWorkflowState state)
    {
        if (state.ActiveRevision != binding.WorkflowRevision || !string.Equals(state.ActiveSpecHash, binding.SpecHash, StringComparison.Ordinal))
        {
            return new(ShouldDispatch: false, SindriErrors.BoardBindingStale.Code, string.Create(CultureInfo.InvariantCulture, $"Pinned revision {binding.Workflow.Value}@{binding.WorkflowRevision} ({binding.SpecHash}) is no longer active; re-approve the binding."));
        }

        return binding.Repo is not null && !string.Equals(binding.Repo, board.Repo, StringComparison.OrdinalIgnoreCase)
            ? new(ShouldDispatch: false, SindriErrors.BoardBindingStale.Code, $"Pinned repo '{binding.Repo}' does not match board repo '{board.Repo}'.")
            : null;
    }

    private static bool MatchesFilter(BoardBindingFilter filter, BoardCardRow card) =>
        MatchesFilterFlags(filter, card) && MatchesFilterText(filter, card);

    private static bool MatchesFilterFlags(BoardBindingFilter filter, BoardCardRow card) =>
        (filter.HasIssue is not { } wantIssue || !string.IsNullOrWhiteSpace(card.IssueKey) == wantIssue)
        && (filter.HasPr is not { } wantPr || !string.IsNullOrWhiteSpace(card.PrimaryPr) == wantPr);

    private static bool MatchesFilterText(BoardBindingFilter filter, BoardCardRow card) =>
        (string.IsNullOrWhiteSpace(filter.IssueKeyPrefix) || (card.IssueKey is { Length: > 0 } key && key.StartsWith(filter.IssueKeyPrefix.Trim(), StringComparison.OrdinalIgnoreCase)))
        && (string.IsNullOrWhiteSpace(filter.SourceKind) || (card.Source is { } source && string.Equals(source.Kind, filter.SourceKind.Trim(), StringComparison.OrdinalIgnoreCase)))
        && (string.IsNullOrWhiteSpace(filter.TitleContains) || card.Title.Contains(filter.TitleContains.Trim(), StringComparison.OrdinalIgnoreCase));

    private static bool MatchesTransition(BoardBindingRow binding, BoardCardRow card, BoardBindingTransition transition) =>
        transition.Event.ToLowerInvariant() switch
        {
            EventEnter => string.Equals(binding.Event, EventEnter, StringComparison.Ordinal)
                && string.Equals(transition.ToColumn, binding.Column, StringComparison.OrdinalIgnoreCase)
                && !string.Equals(transition.FromColumn, binding.Column, StringComparison.OrdinalIgnoreCase),
            EventExit => string.Equals(binding.Event, EventExit, StringComparison.Ordinal)
                && string.Equals(transition.FromColumn, binding.Column, StringComparison.OrdinalIgnoreCase)
                && !string.Equals(transition.ToColumn, binding.Column, StringComparison.OrdinalIgnoreCase),
            EventAction => string.Equals(binding.Event, EventAction, StringComparison.Ordinal)
                && string.Equals(card.Column, binding.Column, StringComparison.OrdinalIgnoreCase)
                && string.Equals(transition.ActionName, binding.ActionName, StringComparison.OrdinalIgnoreCase),
            _ => false,
        };

    private static string Substitute(string template, BoardCardRow card, BoardRow board) =>
        template
            .Replace("{{card.id}}", card.Id.Value, StringComparison.Ordinal)
            .Replace("{{card.title}}", card.Title, StringComparison.Ordinal)
            .Replace("{{card.column}}", card.Column, StringComparison.Ordinal)
            .Replace("{{card.version}}", card.Version.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal)
            .Replace("{{card.issueKey}}", card.IssueKey ?? string.Empty, StringComparison.Ordinal)
            .Replace("{{card.primaryPr}}", card.PrimaryPr ?? string.Empty, StringComparison.Ordinal)
            .Replace("{{board.id}}", board.Id.Value, StringComparison.Ordinal)
            .Replace("{{board.repo}}", board.Repo ?? string.Empty, StringComparison.Ordinal);
}
