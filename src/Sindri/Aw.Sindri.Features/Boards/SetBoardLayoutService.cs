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

/// <summary>Renames a board and/or sets its icon (issue 6105; desk, full human/agent parity).</summary>
internal sealed class SetBoardLayoutService(BoardBindings bindings, ITextScrubber scrubber, ICallerContextAccessor callers, TimeProvider clock)
    : IService<SetBoardLayoutRequest, BoardSettingsResponse>
{
    public async ValueTask<Result<BoardSettingsResponse>> Handle(SetBoardLayoutRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (BoardCardCalls.Caller(callers, "SetBoardLayout") is { IsError: true } refused) { return refused.Error; }
        if (bindings.Held.Current is not { } grant) { return BoardBindings.NotRunning(); }
        if (!request.SetIcon && request.Name is null) { return SindriErrors.InvalidInput.With("pass a name or an icon"); }
        var icon = request.SetIcon ? CleanIcon(request.Icon) : Results.Success<string?>(value: null);
        if (icon.IsError) { return icon.Error; }
        var board = await bindings.LoadBoard(request.Board, cancellationToken).ConfigureAwait(false);
        if (board.IsError) { return board.Error; }
        var name = await NewName(board.Value, request.Name, cancellationToken).ConfigureAwait(false);
        return name.IsError ? name.Error : await Write(board.Value, new BoardLayoutUpdated(board.Value.Id, icon.Value, request.SetIcon, name.Value), grant, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<BoardSettingsResponse>> Write(BoardRow board, BoardLayoutUpdated written, LeaseGrant grant, CancellationToken cancellationToken)
    {
        var key = string.Create(CultureInfo.InvariantCulture, $"board.layout.updated:{board.Id.Value}:{clock.GetUtcNow().UtcTicks}");
        var appended = await bindings.Ledger.Append(bindings.Events.Entry(EventTypes.BoardLayoutUpdated, written, key), grant, cancellationToken).ConfigureAwait(false);
        var after = board with { Name = written.Name ?? board.Name, Icon = written.SetIcon ? written.Icon : board.Icon };
        return appended.IsError ? appended.Error : new BoardSettingsResponse(after, appended.Value.Sequence);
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
