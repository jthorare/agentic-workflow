using System.Globalization;
using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Text;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>Renames a board, updates its icon and/or columns and records renames so bindings and cards follow (issue 6105; desk, full human/agent parity).</summary>
internal sealed class SetBoardLayoutService(BoardBindings bindings, ITextScrubber scrubber, ICallerContextAccessor callers, TimeProvider clock)
    : IService<SetBoardLayoutRequest, BoardSettingsResponse>
{
    private const int MaxIcon = 16;
    private const int MaxColumns = 20;
    private const int MaxColumnName = 40;

    // why: the Linear and pull request sync find these columns by name (BoardLinearColumnMap, BoardPrOnlyCard); without one they put cards in the first column
    private static readonly string[] _syncColumns = ["Backlog", "To Do", "In Progress", "Done", BoardPrOnlyCard.InReview, BoardPrOnlyCard.Drafts];

    internal static Error? CheckSyncNames(BoardRow board, IReadOnlyList<string> after)
    {
        var synced = board.Repo is not null || board.ProjectKey is not null || board.Assignee is not null;
        var lost = synced ? board.Columns.FirstOrDefault(c => _syncColumns.Contains(c, StringComparer.OrdinalIgnoreCase) && !after.Contains(c, StringComparer.OrdinalIgnoreCase)) : null;
        return lost is null ? null : SindriErrors.InvalidInput.With($"Linear and pull request sync put cards in '{lost}' by its name, so a board with a repo or a Linear project keeps that column");
    }

    public async ValueTask<Result<BoardSettingsResponse>> Handle(SetBoardLayoutRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (BoardCardCalls.Caller(callers, "SetBoardLayout") is { IsError: true } refused) { return refused.Error; }
        if (bindings.Held.Current is not { } grant) { return BoardBindings.NotRunning(); }
        var parsed = Parse(request);
        if (parsed.IsError) { return parsed.Error; }
        var board = await bindings.LoadBoard(request.Board, cancellationToken).ConfigureAwait(false);
        return board.IsError ? board.Error : await Apply(board.Value, request, parsed.Value, grant, cancellationToken).ConfigureAwait(false);
    }

    private Result<(string? Icon, IReadOnlyList<string>? Columns)> Parse(SetBoardLayoutRequest request)
    {
        if (!request.SetIcon && request.Columns is null && request.Name is null) { return SindriErrors.InvalidInput.With("pass name, setIcon or columns"); }
        var icon = request.SetIcon ? CleanIcon(request.Icon) : Results.Success<string?>(value: null);
        if (icon.IsError) { return icon.Error; }
        var columns = request.Columns is not null ? CleanColumns(request.Columns) : Results.Success<IReadOnlyList<string>?>(value: null);
        return columns.IsError ? columns.Error : (icon.Value, columns.Value);
    }

    private async ValueTask<Result<BoardSettingsResponse>> Apply(BoardRow board, SetBoardLayoutRequest request, (string? Icon, IReadOnlyList<string>? Columns) parsed, LeaseGrant grant, CancellationToken cancellationToken)
    {
        var renames = parsed.Columns is not null ? CleanRenames(board.Columns, parsed.Columns, request.Renames) : Results.Success<Dictionary<string, string>?>(value: null);
        if (renames.IsError) { return renames.Error; }
        var name = await NewName(board, request.Name, cancellationToken).ConfigureAwait(false);
        if (name.IsError) { return name.Error; }
        if (parsed.Columns is not null && await CheckEmptyRemoved(board, parsed.Columns, renames.Value, cancellationToken).ConfigureAwait(false) is { } blocked) { return blocked; }
        var key = string.Create(CultureInfo.InvariantCulture, $"board.layout.updated:{board.Id.Value}:{clock.GetUtcNow().UtcTicks}");
        var appended = await bindings.Ledger.Append(bindings.Events.Entry(EventTypes.BoardLayoutUpdated, new BoardLayoutUpdated(board.Id, parsed.Icon, request.SetIcon, parsed.Columns, renames.Value, name.Value), key), grant, cancellationToken).ConfigureAwait(false);
        return appended.IsError ? appended.Error : new BoardSettingsResponse(board with { Name = name.Value ?? board.Name, Icon = request.SetIcon ? parsed.Icon : board.Icon, Columns = parsed.Columns ?? board.Columns }, appended.Value.Sequence);
    }

    // why: a board is found by its name (Triage's intake, 'board list'), so the new one is checked like a new board's
    private async ValueTask<Result<string?>> NewName(BoardRow board, string? typed, CancellationToken cancellationToken)
    {
        if (typed is null) { return Results.Success<string?>(value: null); }
        if (DefaultBoard.Name(typed) is not { } line || DefaultBoard.Name(scrubber.Scrub(line)) is not { } name)
        {
            return SindriErrors.InvalidInput.With(string.Create(CultureInfo.InvariantCulture, $"a board name is 1 to {DefaultBoard.MaxName} characters on one line"));
        }
        if (board.Assignee is not null && string.Equals(name, TriageBoardIntake.BoardName, StringComparison.OrdinalIgnoreCase))
        {
            return SindriErrors.InvalidInput.With("Triage receives intake; pick another name for the Assigned to me board");
        }
        var free = await BoardNameCheck.Free(bindings.Views, board.Repo, name, board.Id, cancellationToken).ConfigureAwait(false);
        return free.IsError ? free.Error : Results.Success<string?>(name);
    }

    private Result<string?> CleanIcon(string? raw)
    {
        var trimmed = raw?.Trim();
        if (string.IsNullOrEmpty(trimmed)) { return Results.Success<string?>(value: null); }
        var clean = scrubber.Scrub(trimmed).Trim();
        return clean.Length is > 0 and <= MaxIcon && !clean.Any(char.IsControl) ? Results.Success<string?>(clean) : SindriErrors.InvalidInput.With(string.Create(CultureInfo.InvariantCulture, $"a board icon is at most {MaxIcon} characters on one line"));
    }

    private Result<IReadOnlyList<string>?> CleanColumns(IReadOnlyList<string> raw)
    {
        if (raw.Count is 0 or > MaxColumns) { return SindriErrors.InvalidInput.With(string.Create(CultureInfo.InvariantCulture, $"a board needs 1 to {MaxColumns} columns")); }
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<string>(raw.Count);
        foreach (var item in raw)
        {
            var clean = scrubber.Scrub(item?.Trim() ?? string.Empty).Trim();   // a JSON null is refused like an empty name
            if (clean.Length is 0 or > MaxColumnName || clean.Any(char.IsControl)) { return SindriErrors.InvalidInput.With(string.Create(CultureInfo.InvariantCulture, $"a column name is 1 to {MaxColumnName} characters on one line")); }
            if (!seen.Add(clean)) { return SindriErrors.InvalidInput.With($"duplicate column '{clean}'"); }
            result.Add(clean);
        }
        return Results.Success<IReadOnlyList<string>?>(result);
    }

    private static Result<Dictionary<string, string>?> CleanRenames(IReadOnlyList<string> before, IReadOnlyList<string> after, IReadOnlyDictionary<string, string>? raw)
    {
        if (raw is not { Count: > 0 }) { return Results.Success<Dictionary<string, string>?>(value: null); }
        var renames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var targets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (oldKey, newVal) in raw)
        {
            var oldExact = before.FirstOrDefault(c => string.Equals(c, oldKey.Trim(), StringComparison.OrdinalIgnoreCase));
            var newExact = after.FirstOrDefault(c => string.Equals(c, newVal?.Trim(), StringComparison.OrdinalIgnoreCase));
            if (oldExact is null || newExact is null) { return SindriErrors.InvalidInput.With($"column rename '{oldKey}' -> '{newVal}' does not match the board's columns"); }
            if (string.Equals(oldExact, newExact, StringComparison.Ordinal)) { continue; }
            if (!renames.TryAdd(oldExact, newExact) || !targets.Add(newExact)) { return SindriErrors.InvalidInput.With($"conflicting column rename for '{newExact}'"); }
        }
        return renames.Count > 0 ? renames : Results.Success<Dictionary<string, string>?>(value: null);
    }

    private async ValueTask<Error?> CheckEmptyRemoved(BoardRow board, IReadOnlyList<string> after, Dictionary<string, string>? renames, CancellationToken cancellationToken)
    {
        if (CheckSyncNames(board, after) is { } named) { return named; }
        var cards = await bindings.Views.Where<BoardCardRow>(ViewNames.BoardCards, ViewColumn.Board, board.Id.Value, cancellationToken).ConfigureAwait(false);
        if (cards.IsError) { return cards.Error; }
        var kept = new HashSet<string>(after, StringComparer.OrdinalIgnoreCase);
        // a column whose name another one takes is removed as well, unless it moves to a new name itself
        var taken = new HashSet<string>(renames?.Values ?? Enumerable.Empty<string>(), StringComparer.OrdinalIgnoreCase);
        bool Goes(string column) => (!kept.Contains(column) || taken.Contains(column)) && renames?.ContainsKey(column) != true;
        var blocker = cards.Value.FirstOrDefault(c => !c.Archived && Goes(c.Column));
        if (blocker is not null) { return SindriErrors.InvalidInput.With($"Move cards out of '{blocker.Column}' before removing it"); }
        var bindingRows = await bindings.Views.Where<BoardBindingRow>(ViewNames.BoardBindings, ViewColumn.Board, board.Id.Value, cancellationToken).ConfigureAwait(false);
        if (bindingRows.IsError) { return bindingRows.Error; }
        // why: a workflow that starts from or moves to a column that is gone never runs or never moves its card, without a word; a disabled binding doesn't count
        var bound = bindingRows.Value.FirstOrDefault(b => !b.Disabled && (Goes(b.Column) || (b.OutcomeDestination is { } to && Goes(to))));
        return bound is null ? null : SindriErrors.InvalidInput.With($"Workflow '{bound.Workflow.Value}' uses a column this change removes; disable its binding first or rename the column");
    }
}
