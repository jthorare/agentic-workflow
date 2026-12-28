using System.Globalization;
using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Text;

namespace Aw.Sindri.Features.Boards;

/// <summary>Renames a board or one of its columns, and/or sets its icon (issue 6105; desk, full human/agent parity).</summary>
internal sealed class SetBoardLayoutService(BoardBindings bindings, ITextScrubber scrubber, ICallerContextAccessor callers, TimeProvider clock)
    : IService<SetBoardLayoutRequest, BoardSettingsResponse>
{
    public async ValueTask<Result<BoardSettingsResponse>> Handle(SetBoardLayoutRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (BoardCardCalls.Caller(callers, "SetBoardLayout") is { IsError: true } refused) { return refused.Error; }
        if (bindings.Held.Current is not { } grant) { return BoardBindings.NotRunning(); }
        if (!request.SetIcon && request.Name is null && request.Column is null) { return SindriErrors.InvalidInput.With("pass a name, an icon or a column to rename"); }
        var icon = request.SetIcon ? CleanIcon(request.Icon) : Results.Success<string?>(value: null);
        if (icon.IsError) { return icon.Error; }
        var board = await bindings.LoadBoard(request.Board, cancellationToken).ConfigureAwait(false);
        if (board.IsError) { return board.Error; }
        var name = await NewName(board.Value, request.Name, cancellationToken).ConfigureAwait(false);
        if (name.IsError) { return name.Error; }
        var column = NewColumn(board.Value, request.Column);
        if (column.IsError) { return column.Error; }
        var written = new BoardLayoutUpdated(board.Value.Id, icon.Value, request.SetIcon, name.Value) { Column = column.Value };
        return await Write(board.Value, written, grant, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<BoardSettingsResponse>> Write(BoardRow board, BoardLayoutUpdated written, LeaseGrant grant, CancellationToken cancellationToken)
    {
        // why: two writers that read the same columns share a key, so the second writes nothing and is told
        var stamp = written.Column is null ? clock.GetUtcNow().UtcTicks : board.ColumnsRevision;
        var kind = written.Column is null ? string.Empty : "columns-";
        var key = string.Create(CultureInfo.InvariantCulture, $"board.layout.updated:{board.Id.Value}:{kind}{stamp}");
        var appended = await bindings.Ledger.Append(bindings.Events.Entry(EventTypes.BoardLayoutUpdated, written, key), grant, cancellationToken).ConfigureAwait(false);
        if (appended.IsError) { return appended.Error; }
        if (written.Column is not null && appended.Value.AlreadyRecorded) { return SindriErrors.InvalidInput.With("the columns changed meanwhile; nothing was renamed (look at the board again)"); }
        var after = board with { Name = written.Name ?? board.Name, Icon = written.SetIcon ? written.Icon : board.Icon };
        if (written.Column is { } rename)
        {
            after = after with { Columns = [.. board.Columns.Select(c => rename.Apply(c)!)], ColumnsRevision = board.ColumnsRevision + 1 };
        }

        return new BoardSettingsResponse(after, appended.Value.Sequence);
    }

    // why: a board is found by its name (Triage's intake, 'board list'), so the new one is checked like a new board's
    private async ValueTask<Result<string?>> NewName(BoardRow board, string? typed, CancellationToken cancellationToken)
    {
        if (typed is null) { return Results.Success<string?>(value: null); }
        if (DefaultBoard.Name(typed) is not { } line || DefaultBoard.Name(scrubber.Scrub(line)) is not { } name)
        {
            return SindriErrors.InvalidInput.With(string.Create(CultureInfo.InvariantCulture, $"a board name is 1 to {DefaultBoard.MaxName} characters on one line"));
        }

        if (Reserved(board, name) is { } reserved) { return reserved; }
        var free = await BoardNameCheck.Free(bindings.Views, board.Repo, name, board.Id, cancellationToken).ConfigureAwait(false);
        return free.IsError ? free.Error : Results.Success<string?>(name);
    }

    private Result<BoardColumnRename?> NewColumn(BoardRow board, BoardColumnRename? asked)
    {
        if (asked is null) { return Results.Success<BoardColumnRename?>(value: null); }
        if (BoardCardRules.Column(board.Columns, asked.From) is not { } from)
        {
            return SindriErrors.InvalidInput.With($"the board {board.Id.Value} has no column to rename by that name (its columns: {string.Join(", ", board.Columns)})");
        }

        if (BoardCardRules.Line(asked.To, DefaultBoard.MaxName) is not { } line || BoardCardRules.Line(scrubber.Scrub(line), DefaultBoard.MaxName) is not { } to)
        {
            return SindriErrors.InvalidInput.With(string.Create(CultureInfo.InvariantCulture, $"a column name is 1 to {DefaultBoard.MaxName} characters on one line"));
        }

        var taken = board.Columns.Any(c => !string.Equals(c, from, StringComparison.Ordinal) && string.Equals(c, to, StringComparison.OrdinalIgnoreCase));
        return taken || string.Equals(from, to, StringComparison.Ordinal)
            ? SindriErrors.InvalidInput.With("the board already has a column by that name")
            : Results.Success<BoardColumnRename?>(new BoardColumnRename(from, to));
    }

    // why: Linear triage takes the oldest open board named 'Triage' of any repo, so no other board may take the name, and the one that has it keeps it
    private static Error? Reserved(BoardRow board, string name)
    {
        var wasTriage = string.Equals(board.Name, TriageBoardIntake.BoardName, StringComparison.OrdinalIgnoreCase);
        var isTriage = string.Equals(name, TriageBoardIntake.BoardName, StringComparison.OrdinalIgnoreCase);
        if (wasTriage == isTriage) { return null; }
        if (wasTriage) { return SindriErrors.InvalidInput.With("Linear triage finds this board by its name, so it stays Triage"); }
        return SindriErrors.InvalidInput.With(board.Assignee is null
            ? "Linear triage puts new issues on the board named Triage; pick another name"
            : "Triage receives intake; pick another name for the Assigned to me board");
    }

    private Result<string?> CleanIcon(string? raw)
    {
        var trimmed = raw?.Trim();
        if (string.IsNullOrEmpty(trimmed)) { return Results.Success<string?>(value: null); }
        var clean = scrubber.Scrub(trimmed).Trim();
        return BoardIconText.IsUsable(clean)
            ? Results.Success<string?>(clean)
            : SindriErrors.InvalidInput.With(string.Create(CultureInfo.InvariantCulture, $"a board icon is at most {BoardIconText.MaxElements} visible characters or emoji on one line"));
    }
}
