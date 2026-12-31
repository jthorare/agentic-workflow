using Aw.Kernel;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Api.Boards;

namespace Aw.Sindri.Ui.Phone.Intents;

/// <summary>Board status and automation-guarded card creation handlers.</summary>
#pragma warning disable MA0182 // why: only the iPhone head uses it, and that project builds on a Mac
internal sealed partial class PhoneIntentDispatcher
#pragma warning restore MA0182
{
    private Task<IntentResponse> HandleCheckBoardStatusAsync(IntentRequest request, CancellationToken cancellationToken) =>
        RunIntentAsync("CheckBoardStatus", request.ComputerId, isIdempotentRead: true, (ctx, ct) => CheckBoardStatusLiveAsync(ctx, request.Board, ct), cancellationToken);

    private async Task<IntentResponse> RunIntentAsync(
        string intentName,
        string? computerId,
        bool isIdempotentRead,
        Func<IntentRunContext, CancellationToken, Task<Result<IntentResponse>>> action,
        CancellationToken cancellationToken)
    {
        var run = await _runner.ExecuteAsync(intentName, computerId, isIdempotentRead, action, cancellationToken).ConfigureAwait(false);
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
            ? IntentResponse.Failure(PhoneIntentErrors.BoardNotFound.Code, $"Couldn't load that board{_formatter.WhereSuffix(mac, ctx.MultipleComputers)}.")
            : _formatter.FormatBoardStatus(board.Value.Board, computerId, ctx.Saved.Computer.Name, ctx.MultipleComputers);
    }

    private Task<IntentResponse> HandleAddBoardCardAsync(IntentRequest request, CancellationToken cancellationToken)
    {
        var title = TrimOrNull(request.Title);
        var boardQuery = TrimOrNull(request.Board);
        return title is null || boardQuery is null
            ? Task.FromResult(IntentResponse.Failure(PhoneIntentErrors.InvalidRequest.Code, "Specify both a board and a card title."))
            : RunIntentAsync("AddBoardCard", request.ComputerId, isIdempotentRead: false, (ctx, ct) => AddBoardCardLiveAsync(ctx, boardQuery, request, ct), cancellationToken);
    }

    private async Task<Result<IntentResponse>> AddBoardCardLiveAsync(
        IntentRunContext ctx,
        string boardQuery,
        IntentRequest request,
        CancellationToken ct)
    {
        var computerId = ctx.Saved.Computer.Id.Value;
        var mac = _formatter.Scrub(ctx.Saved.Computer.Name);
        var resolved = await ResolveBoardLiveAsync(ctx, boardQuery, ct).ConfigureAwait(false);
        if (resolved.IsError)
        {
            return resolved.Error;
        }

        if (resolved.Value.Kind != BoardMatchKind.Matched)
        {
            return UnresolvedBoardResponse(resolved.Value, boardQuery, computerId, mac, ctx.MultipleComputers);
        }

        var target = resolved.Value.Board!; // why: Kind == Matched guarantees Board is non-null
        var column = TrimOrNull(request.Column) ?? TrimOrNull(target.DefaultColumn);
        var guard = await CheckBoardAutomationAsync(ctx, target, column, request.HandsOff, ct).ConfigureAwait(false);
        if (guard.IsError)
        {
            return guard.Error;
        }

        if (guard.Value.RequiresForeground)
        {
            var prompt = IntentSpokenFormatter.TruncateText($"Open Sindri to add that card to {_formatter.Scrub(target.Name)}{_formatter.WhereSuffix(mac, ctx.MultipleComputers)}.");
            return IntentResponse.Foreground("board_automation", prompt, "boards", target.Id) with { ComputerId = computerId, ComputerName = mac };
        }

        var spec = new CardCreateSpec(target, request.Title!.Trim(), column, guard.Value.DefaultHandsOff); // why: validated in HandleAddBoardCardAsync
        return await CreateCardAndApplyHandsOffAsync(ctx, spec, ct).ConfigureAwait(false);
    }

    private async Task<Result<IntentResponse>> CreateCardAndApplyHandsOffAsync(
        IntentRunContext ctx,
        CardCreateSpec spec,
        CancellationToken ct)
    {
        var mac = _formatter.Scrub(ctx.Saved.Computer.Name);
        var added = await ctx.Api.AddBoardCard(ctx.Address, new AddBoardCardBody(spec.Target.Id, spec.Title, spec.Column), ct).ConfigureAwait(false);
        if (added.IsError)
        {
            return added.Error;
        }

        if (spec.SetHandsOff)
        {
            var handsOffResult = await EnsureHandsOffAsync(ctx, spec, added.Value.Card, mac, ct).ConfigureAwait(false);
            if (handsOffResult is not null)
            {
                return handsOffResult;
            }
        }

        var suffix = spec.SetHandsOff ? " with hands-off on" : string.Empty;
        var spoken = IntentSpokenFormatter.TruncateText($"Added {_formatter.Scrub(spec.Title)} to {_formatter.Scrub(spec.Target.Name)}{suffix}{_formatter.WhereSuffix(mac, ctx.MultipleComputers)}.");
        return new IntentResponse(Ok: true, spoken)
        {
            ComputerId = ctx.Saved.Computer.Id.Value,
            ComputerName = mac,
            TargetTab = "boards",
            TargetId = added.Value.Card?.Id,
        };
    }

    private static readonly TimeSpan _rollbackGraceTimeout = TimeSpan.FromSeconds(2);

    private async Task<Result<IntentResponse>?> EnsureHandsOffAsync(
        IntentRunContext ctx,
        CardCreateSpec spec,
        BoardCardRowView? created,
        string mac,
        CancellationToken ct)
    {
        var computerId = ctx.Saved.Computer.Id.Value;
        var where = _formatter.WhereSuffix(mac, ctx.MultipleComputers);
        if (created is null)
        {
            var prompt = IntentSpokenFormatter.TruncateText($"Added {_formatter.Scrub(spec.Title)}, but open Sindri to confirm hands-off on {_formatter.Scrub(spec.Target.Name)}{where}.");
            return IntentResponse.Foreground("hands_off_unconfirmed", prompt, "boards", spec.Target.Id) with { ComputerId = computerId, ComputerName = mac };
        }

        if (created.HandsOff)
        {
            return null;
        }

        var (markedOk, markedError) = await TrySetHandsOffAsync(ctx, created, ct).ConfigureAwait(false);
        if (markedOk)
        {
            return null;
        }

        if (await TryArchiveCompensateAsync(ctx, created).ConfigureAwait(false))
        {
            if (markedError is { } error)
            {
                return error;
            }

            ct.ThrowIfCancellationRequested();
        }

        var failedPrompt = IntentSpokenFormatter.TruncateText($"Added {_formatter.Scrub(spec.Title)}, but couldn't turn on hands-off. Open Sindri to check {_formatter.Scrub(spec.Target.Name)}{where}.");
        return IntentResponse.Foreground("hands_off_failed", failedPrompt, "boards", created.Id) with { ComputerId = computerId, ComputerName = mac };
    }

    private static async Task<(bool Ok, Error? Error)> TrySetHandsOffAsync(IntentRunContext ctx, BoardCardRowView created, CancellationToken ct)
    {
        try
        {
            var marked = await ctx.Api.SetBoardCardHandsOff(ctx.Address, created.Id, on: true, created.Version, ct).ConfigureAwait(false);
            return marked.IsSuccess ? (true, null) : (false, marked.Error);
        }
        catch (OperationCanceledException)
        {
            return (false, null);
        }
    }

    private async Task<bool> TryArchiveCompensateAsync(IntentRunContext ctx, BoardCardRowView created)
    {
        using var graceCts = new CancellationTokenSource(_rollbackGraceTimeout, _clock);
        try
        {
            var rolledBack = await ctx.Api.SetBoardCardArchived(ctx.Address, created.Id, archived: true, created.Version, graceCts.Token).ConfigureAwait(false);
            return rolledBack.IsSuccess;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }

    private async Task<Result<(bool RequiresForeground, bool DefaultHandsOff)>> CheckBoardAutomationAsync(
        IntentRunContext ctx,
        BoardSummary board,
        string? targetColumn,
        bool? requestedHandsOff,
        CancellationToken ct)
    {
        var bindings = await ctx.Api.ListBoardBindings(ctx.Address, board.Id, ct).ConfigureAwait(false);
        if (bindings.IsError)
        {
            if (bindings.Error.Kind == ErrorKind.NotFound || bindings.Error.IsNotFound())
            {
                _boards.Invalidate(ctx.Saved.Computer.Id.Value);
            }

            // Fail closed when bindings cannot be read: propagate the error without creating any card.
            return bindings.Error;
        }

        var activeBindings = ActiveBindings(bindings.Value);
        if (ColumnHasActiveBinding(activeBindings, targetColumn))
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

    private static bool ColumnHasActiveBinding(List<BoardBindingRowView> activeBindings, string? targetColumn) =>
        activeBindings.Exists(b => string.IsNullOrWhiteSpace(targetColumn) || string.Equals(b.Column.Trim(), targetColumn, StringComparison.OrdinalIgnoreCase));

    private static List<BoardBindingRowView> ActiveBindings(BoardBindingsListView list) =>
        [.. (list.Bindings ?? []).Concat(list.SkillRules ?? []).Where(static b => !b.Paused && !b.Disabled)];

    private async Task<Result<BoardMatch>> ResolveBoardAsync(IntentRunContext ctx, string query, CancellationToken ct) =>
        _boards.Resolve(ctx.Saved.Computer.Id.Value, query) is { Kind: not BoardMatchKind.NotFound } cached
            ? cached
            : await ResolveBoardLiveAsync(ctx, query, ct).ConfigureAwait(false);

    private async Task<Result<BoardMatch>> ResolveBoardLiveAsync(IntentRunContext ctx, string query, CancellationToken ct)
    {
        var computerId = ctx.Saved.Computer.Id.Value;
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
        return IntentResponse.Failure(PhoneIntentErrors.BoardNotFound.Code, notFound) with { ComputerId = computerId, ComputerName = mac };
    }

    private readonly record struct CardCreateSpec(BoardSummary Target, string Title, string? Column, bool SetHandsOff);
}
