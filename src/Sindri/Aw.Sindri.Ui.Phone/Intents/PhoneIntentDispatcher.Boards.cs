using Aw.Kernel;
using Aw.Sindri.Ui.Api.Boards;

namespace Aw.Sindri.Ui.Phone.Intents;

/// <summary>Board status and automation-guarded card creation handlers.</summary>
public sealed partial class PhoneIntentDispatcher
{
    private async Task<IntentResponse> HandleCheckBoardStatusAsync(IntentRequest request, CancellationToken cancellationToken)
    {
        var run = await _runner.ExecuteAsync(
            "CheckBoardStatus",
            request.ComputerId,
            isIdempotentRead: true,
            (ctx, ct) => CheckBoardStatusLiveAsync(ctx, request.Board, ct),
            cancellationToken).ConfigureAwait(false);
        return run.IsSuccess ? run.Value : ErrorResponse(run.Error);
    }

    private async Task<Result<IntentResponse>> CheckBoardStatusLiveAsync(IntentRunContext ctx, string? boardQuery, CancellationToken ct)
    {
        var computerId = ctx.Saved.Computer.Id.Value;
        var mac = _formatter.Scrub(ctx.Saved.Computer.Name);
        if (string.IsNullOrWhiteSpace(boardQuery))
        {
            var list = await ctx.Api.ListBoards(ctx.Address, ct).ConfigureAwait(false);
            if (list.IsError)
            {
                return list.Error;
            }

            var boards = list.Value.Boards ?? [];
            _boards.Update(computerId, boards);
            return _formatter.FormatBoardList(boards, computerId, ctx.Saved.Computer.Name, ctx.MultipleComputers);
        }

        var resolved = await ResolveBoardAsync(ctx, boardQuery, ct).ConfigureAwait(false);
        if (resolved.IsError)
        {
            return resolved.Error;
        }

        if (resolved.Value.Kind != BoardMatchKind.Matched)
        {
            return UnresolvedBoardResponse(resolved.Value, boardQuery, computerId, mac, ctx.MultipleComputers);
        }

        var board = await ctx.Api.GetBoard(ctx.Address, resolved.Value.Board!.Id, ct).ConfigureAwait(false); // why: Kind == Matched guarantees Board is non-null
        if (board.IsError)
        {
            return board.Error;
        }

        return board.Value.Board is null
            ? IntentResponse.Failure("INTENT-BOARD-NOT-FOUND", $"Couldn't load that board{_formatter.WhereSuffix(mac, ctx.MultipleComputers)}.")
            : _formatter.FormatBoardStatus(board.Value.Board, computerId, ctx.Saved.Computer.Name, ctx.MultipleComputers);
    }

    private async Task<IntentResponse> HandleAddBoardCardAsync(IntentRequest request, CancellationToken cancellationToken)
    {
        var title = request.Title?.Trim() ?? string.Empty;
        var boardQuery = request.Board?.Trim() ?? string.Empty;
        if (title.Length == 0 || boardQuery.Length == 0)
        {
            return IntentResponse.Failure("INTENT-INVALID-REQUEST", "Specify both a board and a card title.");
        }

        var run = await _runner.ExecuteAsync(
            "AddBoardCard",
            request.ComputerId,
            isIdempotentRead: false,
            (ctx, ct) => AddBoardCardLiveAsync(ctx, boardQuery, request, ct),
            cancellationToken).ConfigureAwait(false);
        return run.IsSuccess ? run.Value : ErrorResponse(run.Error);
    }

    private async Task<Result<IntentResponse>> AddBoardCardLiveAsync(
        IntentRunContext ctx,
        string boardQuery,
        IntentRequest request,
        CancellationToken ct)
    {
        var computerId = ctx.Saved.Computer.Id.Value;
        var mac = _formatter.Scrub(ctx.Saved.Computer.Name);
        var resolved = await ResolveBoardAsync(ctx, boardQuery, ct).ConfigureAwait(false);
        if (resolved.IsError)
        {
            return resolved.Error;
        }

        if (resolved.Value.Kind != BoardMatchKind.Matched)
        {
            return UnresolvedBoardResponse(resolved.Value, boardQuery, computerId, mac, ctx.MultipleComputers);
        }

        var target = resolved.Value.Board!; // why: Kind == Matched guarantees Board is non-null
        var (requiresForeground, defaultHandsOff) = await CheckBoardAutomationAsync(ctx, target, request.Column, request.HandsOff, ct).ConfigureAwait(false);
        if (requiresForeground)
        {
            var prompt = IntentSpokenFormatter.TruncateText($"Open Sindri to add that card to {_formatter.Scrub(target.Name)}{_formatter.WhereSuffix(mac, ctx.MultipleComputers)}.");
            return IntentResponse.Foreground("board_automation", prompt, "boards", target.Id) with { ComputerId = computerId, ComputerName = mac };
        }

        return await CreateCardAndApplyHandsOffAsync(ctx, target, request, defaultHandsOff, ct).ConfigureAwait(false);
    }

    private async Task<Result<IntentResponse>> CreateCardAndApplyHandsOffAsync(
        IntentRunContext ctx,
        BoardSummary target,
        IntentRequest request,
        bool setHandsOff,
        CancellationToken ct)
    {
        var title = request.Title!.Trim(); // why: validated non-whitespace in HandleAddBoardCardAsync
        var mac = _formatter.Scrub(ctx.Saved.Computer.Name);
        var added = await ctx.Api.AddBoardCard(ctx.Address, new AddBoardCardBody(target.Id, title, request.Column), ct).ConfigureAwait(false);
        if (added.IsError)
        {
            return added.Error;
        }

        if (setHandsOff && added.Value.Card is { } created && !created.HandsOff)
        {
            var marked = await ctx.Api.SetBoardCardHandsOff(ctx.Address, created.Id, on: true, created.Version, ct).ConfigureAwait(false);
            if (marked.IsError)
            {
                return marked.Error;
            }
        }

        var suffix = setHandsOff ? " with hands-off on" : string.Empty;
        var spoken = IntentSpokenFormatter.TruncateText($"Added {_formatter.Scrub(title)} to {_formatter.Scrub(target.Name)}{suffix}{_formatter.WhereSuffix(mac, ctx.MultipleComputers)}.");
        return new IntentResponse(Ok: true, spoken)
        {
            ComputerId = ctx.Saved.Computer.Id.Value,
            ComputerName = mac,
            TargetTab = "boards",
            TargetId = added.Value.Card?.Id,
        };
    }

    private static async Task<(bool RequiresForeground, bool DefaultHandsOff)> CheckBoardAutomationAsync(
        IntentRunContext ctx,
        BoardSummary board,
        string? requestedColumn,
        bool? requestedHandsOff,
        CancellationToken ct)
    {
        var bindings = await ctx.Api.ListBoardBindings(ctx.Address, board.Id, ct).ConfigureAwait(false);
        if (bindings.IsError)
        {
            // Fail closed when bindings cannot be read: never risk triggering an unknown workflow headlessly.
            return (RequiresForeground: true, DefaultHandsOff: true);
        }

        var activeBindings = ActiveBindings(bindings.Value);
        var targetColumn = string.IsNullOrWhiteSpace(requestedColumn) ? board.DefaultColumn : requestedColumn.Trim();
        var columnHasActiveBinding = activeBindings.Exists(b =>
            string.IsNullOrWhiteSpace(targetColumn)
            || string.Equals(b.Column.Trim(), targetColumn, StringComparison.OrdinalIgnoreCase));
        if (columnHasActiveBinding)
        {
            // AddBoardCard has no atomic HandsOff parameter, so adding to a bound column could trigger automation immediately.
            return (RequiresForeground: true, DefaultHandsOff: true);
        }

        var hasAutomation = board.AutoMove || bindings.Value.AutoMove || activeBindings.Count > 0;
        if (hasAutomation && requestedHandsOff == false)
        {
            return (RequiresForeground: true, DefaultHandsOff: false);
        }

        return (RequiresForeground: false, DefaultHandsOff: hasAutomation || requestedHandsOff == true);
    }

    private static List<BoardBindingRowView> ActiveBindings(BoardBindingsListView list)
    {
        var all = (list.Bindings ?? []).Concat(list.SkillRules ?? []);
        return [.. all.Where(static b => !b.Paused && !b.Disabled)];
    }

    private async Task<Result<BoardMatch>> ResolveBoardAsync(IntentRunContext ctx, string query, CancellationToken ct)
    {
        var computerId = ctx.Saved.Computer.Id.Value;
        var cached = _boards.Resolve(computerId, query);
        if (cached.Kind != BoardMatchKind.NotFound)
        {
            return cached;
        }

        var listed = await ctx.Api.ListBoards(ctx.Address, ct).ConfigureAwait(false);
        if (listed.IsError)
        {
            return listed.Error;
        }

        _boards.Update(computerId, listed.Value.Boards ?? []);
        return _boards.Resolve(computerId, query);
    }

    private IntentResponse UnresolvedBoardResponse(BoardMatch match, string query, string computerId, string mac, bool multi)
    {
        if (match.Kind == BoardMatchKind.Ambiguous && match.Candidates is { Count: > 0 } candidates)
        {
            var names = candidates.Take(IntentSpokenFormatter.MaxItems).Select(c => _formatter.Scrub(c.Name)).ToList();
            var spoken = IntentSpokenFormatter.TruncateText($"Which board did you mean{_formatter.WhereSuffix(mac, multi)}: {string.Join(", ", names)}?");
            return new IntentResponse(Ok: true, spoken)
            {
                ComputerId = computerId,
                ComputerName = mac,
                Ambiguous = true,
                Choices = names,
            };
        }

        var notFound = IntentSpokenFormatter.TruncateText($"Couldn't find a board named {_formatter.Scrub(query)}{_formatter.WhereSuffix(mac, multi)}.");
        return IntentResponse.Failure("INTENT-BOARD-NOT-FOUND", notFound) with { ComputerId = computerId, ComputerName = mac };
    }
}
