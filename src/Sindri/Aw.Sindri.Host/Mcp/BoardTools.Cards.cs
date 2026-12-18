using System.Globalization;
using System.Text.Json;
using Aw.Context.Core;
using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Features.Boards;
using ModelContextProtocol.Protocol;

namespace Aw.Sindri.Host.Mcp;

internal static partial class BoardTools
{
    private static readonly (string Name, BoardCardLinkKind Kind)[] _linkKinds =
        [("pr", BoardCardLinkKind.Pr), ("run", BoardCardLinkKind.Run), ("session", BoardCardLinkKind.Session), ("branch", BoardCardLinkKind.Branch), ("evidence", BoardCardLinkKind.Evidence)];

    private static async ValueTask<CallToolResult> CallCardUpsert(IServiceProvider services, IDictionary<string, JsonElement>? arguments, CancellationToken ct)
    {
        var parsed = ReadUpsert(arguments);
        if (parsed.IsError)
        {
            return McpResults.Failure(services, parsed.Error);
        }

        var (request, pr) = parsed.Value;
        if (pr is not null && await PreCheckPrLink(services, request, pr, ct).ConfigureAwait(false) is { } preCheckError)
        {
            return McpResults.Failure(services, preCheckError);
        }

        var upserted = await services.GetRequiredService<IService<UpsertBoardCardRequest, BoardCardResponse>>()
            .Handle(request, ct).ConfigureAwait(false);
        if (upserted.IsError)
        {
            return McpResults.Failure(services, upserted.Error);
        }

        var catchUp = await CatchUp(services, upserted.Value.Accepted.Sequence, ct).ConfigureAwait(false);
        return pr is null
            ? McpResults.From(services, upserted, CardSummary, FencePlan.BoardCard)
            : await LinkPrimaryPr(services, upserted.Value, pr, catchUp, ct).ConfigureAwait(false);
    }

    private static async ValueTask<CallToolResult> LinkPrimaryPr(IServiceProvider services, BoardCardResponse upserted, string pr, Error? catchUp, CancellationToken ct)
    {
        if (catchUp is not null)
        {
            return McpResults.Failure(services, new Error(catchUp.Code, catchUp.Kind, $"card {upserted.Card.Id.Value} was written, but views did not catch up before linking PR {pr}: {catchUp.Message} (fix: link it with {CardLink})"));
        }

        var linked = await services.GetRequiredService<IService<LinkBoardCardRequest, BoardCardResponse>>()
            .Handle(new LinkBoardCardRequest(upserted.Card.Id.Value, BoardCardLinkKind.Pr, pr, Primary: true), ct).ConfigureAwait(false);
        if (linked.IsError)
        {
            return McpResults.Failure(services, linked.Error.Message.Contains(upserted.Card.Id.Value, StringComparison.Ordinal)
                ? linked.Error
                : new Error(linked.Error.Code, linked.Error.Kind, $"card {upserted.Card.Id.Value} was written, but linking PR {pr} failed: {linked.Error.Message}"));
        }

        // why: if Upsert changed the card (title/issueKey) while pr was already PrimaryPr, Link returns Changed=false, Sequence=0; preserve both
        var merged = new BoardCardResponse(
            new CommandAccepted(linked.Value.Accepted.CommandId, linked.Value.Accepted.Sequence > 0 ? linked.Value.Accepted.Sequence : upserted.Accepted.Sequence),
            linked.Value.Card,
            upserted.Changed || linked.Value.Changed);
        return await CardResult(services, Aw.Kernel.Results.Success(merged), ct).ConfigureAwait(false);
    }

    // why: avoid leaving an orphan card when 'pr' is already held by another card or views are stalled/rebuilding before Upsert writes
    private static async ValueTask<Error?> PreCheckPrLink(IServiceProvider services, UpsertBoardCardRequest request, string pr, CancellationToken ct)
    {
        var head = await services.GetRequiredService<ILedgerStore>().Head(ct).ConfigureAwait(false);
        if (head.IsError)
        {
            return head.Error;
        }

        var waited = await services.GetRequiredService<IProjectorStatus>().WaitFor(head.Value, SindriTools.WaitForViews, ct).ConfigureAwait(false);
        if (waited.IsError)
        {
            return waited.Error;
        }

        return BoardCardTarget.Of(BoardCardLinkKind.Pr, pr) is { } target
            ? await FindPrConflict(services.GetRequiredService<IViewReader>(), request, target, ct).ConfigureAwait(false)
            : null;
    }

    private static async ValueTask<Error?> FindPrConflict(IViewReader views, UpsertBoardCardRequest request, string target, CancellationToken ct)
    {
        var lines = await views.Where<BoardCardHistoryRow>(ViewNames.BoardCardHistory, ViewColumn.Target, target, ct).ConfigureAwait(false);
        if (lines.IsError)
        {
            return lines.Error;
        }

        var targetCard = TargetCardId(request);
        foreach (var holderId in lines.Value.Where(l => l.IsHold() && l.Card != targetCard).Select(static l => l.Card).Distinct())
        {
            var other = await views.Get<BoardCardRow>(ViewNames.BoardCards, holderId.Value, ct).ConfigureAwait(false);
            if (other.IsError || other.Value is not null)
            {
                return other.IsError
                    ? other.Error
                    : SindriErrors.CardLinkConflict.With($"{target} is linked to the card {holderId.Value}, which is other work. Nothing was created or merged.");
            }
        }

        return null;
    }

    private static BoardCardId? TargetCardId(UpsertBoardCardRequest request) =>
        BoardId.TryFrom(request.Board?.Trim() ?? string.Empty, out var boardId)
            ? BoardCardIds.TryDeterministic(boardId, request.LinearIssue, request.Workspace, request.LocalKey)
            : null;

    private static Result<(UpsertBoardCardRequest Request, string? Pr)> ReadUpsert(IDictionary<string, JsonElement>? arguments)
    {
        var refused = McpArguments.Only(CardUpsert, arguments, "board", "title", "column", "source", "linearIssue", "workspace", "localKey", "issueKey", "pr");
        var board = McpArguments.RequiredString(CardUpsert, arguments, "board", "brd_0123456789abcdef");
        var title = McpArguments.RequiredString(CardUpsert, arguments, "title", "Ship board tools");
        var column = McpArguments.OptionalString(CardUpsert, arguments, "column");
        var source = McpArguments.OptionalString(CardUpsert, arguments, "source");
        var linearIssue = McpArguments.OptionalString(CardUpsert, arguments, "linearIssue");
        var workspace = McpArguments.OptionalString(CardUpsert, arguments, "workspace");
        var localKey = McpArguments.OptionalString(CardUpsert, arguments, "localKey");
        var issueKey = McpArguments.OptionalString(CardUpsert, arguments, "issueKey");
        var pr = McpArguments.OptionalString(CardUpsert, arguments, "pr");
        if (McpArguments.FirstError(refused, McpArguments.Failed(board), McpArguments.Failed(title), McpArguments.Failed(column), McpArguments.Failed(source), McpArguments.Failed(linearIssue), McpArguments.Failed(workspace), McpArguments.Failed(localKey), McpArguments.Failed(issueKey), McpArguments.Failed(pr)) is { } error)
        {
            return error;
        }

        if (SourceError(source.Value, linearIssue.Value, localKey.Value) is { } sourceError)
        {
            return sourceError;
        }

        if (pr.Value is not null && BoardCardTarget.Of(BoardCardLinkKind.Pr, pr.Value) is null)
        {
            return SindriErrors.InvalidInput.With("a PR is named owner/name#42");
        }

        return (new UpsertBoardCardRequest(board.Value, title.Value, linearIssue.Value, issueKey.Value, workspace.Value, localKey.Value, column.Value), pr.Value);
    }

    private static async ValueTask<CallToolResult> CallCardLink(IServiceProvider services, IDictionary<string, JsonElement>? arguments, CancellationToken ct)
    {
        var refused = McpArguments.Only(CardLink, arguments, "card", "pr", "run", "session", "branch", "evidence", "primary", "from", "version");
        var card = McpArguments.RequiredString(CardLink, arguments, "card", "crd_0123456789abcdef");
        var primary = McpArguments.OptionalBool(CardLink, arguments, "primary");
        var from = McpArguments.OptionalString(CardLink, arguments, "from");
        var version = McpArguments.OptionalLong(CardLink, arguments, "version", min: 1);
        if ((refused ?? McpArguments.Failed(card) ?? McpArguments.Failed(primary) ?? McpArguments.Failed(from) ?? McpArguments.Failed(version)) is { } error)
        {
            return McpResults.Failure(services, error);
        }

        var target = ReadLinkTarget(arguments);
        if (target.IsError)
        {
            return McpResults.Failure(services, target.Error);
        }

        var linked = await services.GetRequiredService<IService<LinkBoardCardRequest, BoardCardResponse>>()
            .Handle(new LinkBoardCardRequest(card.Value, target.Value.Kind, target.Value.Reference, primary.Value == true, from.Value, version.Value), ct).ConfigureAwait(false);
        return await CardResult(services, linked, ct).ConfigureAwait(false);
    }

    private static async ValueTask<CallToolResult> CallCardMove(IServiceProvider services, IDictionary<string, JsonElement>? arguments, CancellationToken ct)
    {
        var refused = McpArguments.Only(CardMove, arguments, "card", "column", "version");
        var card = McpArguments.RequiredString(CardMove, arguments, "card", "crd_0123456789abcdef");
        var column = McpArguments.RequiredString(CardMove, arguments, "column", "In Progress");
        var version = McpArguments.OptionalLong(CardMove, arguments, "version", min: 1);
        if ((refused ?? McpArguments.Failed(card) ?? McpArguments.Failed(column) ?? McpArguments.Failed(version)) is { } error)
        {
            return McpResults.Failure(services, error);
        }

        var moved = await services.GetRequiredService<IService<MoveBoardCardRequest, BoardCardResponse>>()
            .Handle(new MoveBoardCardRequest(card.Value, column.Value, version.Value), ct).ConfigureAwait(false);
        return await CardResult(services, moved, ct).ConfigureAwait(false);
    }

    private static async ValueTask<CallToolResult> CallCardReopen(IServiceProvider services, IDictionary<string, JsonElement>? arguments, CancellationToken ct)
    {
        var refused = McpArguments.Only(CardReopen, arguments, "card", "reason", "revertPr", "version");
        var card = McpArguments.RequiredString(CardReopen, arguments, "card", "crd_0123456789abcdef");
        var reason = McpArguments.RequiredString(CardReopen, arguments, "reason", "Regression found in staging");
        var revertPr = McpArguments.OptionalString(CardReopen, arguments, "revertPr");
        var version = McpArguments.OptionalLong(CardReopen, arguments, "version", min: 1);
        if ((refused ?? McpArguments.Failed(card) ?? McpArguments.Failed(reason) ?? McpArguments.Failed(revertPr) ?? McpArguments.Failed(version)) is { } error)
        {
            return McpResults.Failure(services, error);
        }

        var reopened = await services.GetRequiredService<IService<ReopenBoardCardRequest, BoardCardResponse>>()
            .Handle(new ReopenBoardCardRequest(card.Value, reason.Value, revertPr.Value, version.Value), ct).ConfigureAwait(false);
        return await CardResult(services, reopened, ct).ConfigureAwait(false);
    }

    private static async ValueTask<CallToolResult> CallCardHandsOff(IServiceProvider services, IDictionary<string, JsonElement>? arguments, CancellationToken ct)
    {
        var refused = McpArguments.Only(CardHandsOff, arguments, "card", "on", "off", "version");
        var card = McpArguments.RequiredString(CardHandsOff, arguments, "card", "crd_0123456789abcdef");
        var on = McpArguments.OptionalBool(CardHandsOff, arguments, "on");
        var off = McpArguments.OptionalBool(CardHandsOff, arguments, "off");
        var version = McpArguments.OptionalLong(CardHandsOff, arguments, "version", min: 1);
        if (McpArguments.FirstError(refused, McpArguments.Failed(card), McpArguments.Failed(on), McpArguments.Failed(off), McpArguments.Failed(version)) is { } error)
        {
            return McpResults.Failure(services, error);
        }

        var flag = ReadHandsOffFlag(on.Value, off.Value, card.Value);
        if (flag.IsError)
        {
            return McpResults.Failure(services, flag.Error);
        }

        var updated = await services.GetRequiredService<IService<SetBoardCardHandsOffRequest, BoardCardHandsOffResponse>>()
            .Handle(new SetBoardCardHandsOffRequest(card.Value, flag.Value, version.Value), ct).ConfigureAwait(false);
        if (updated.IsSuccess)
        {
            _ = await CatchUp(services, updated.Value.Accepted.Sequence, ct).ConfigureAwait(false);
        }

        return McpResults.From(services, updated, static r => string.Create(CultureInfo.InvariantCulture, $"card {r.Card.Id.Value} handsOff={(r.Card.HandsOff ? "on" : "off")} (v{r.Card.Version}, cancelled {r.Cancelled.Count} run(s))"), FencePlan.BoardCard);
    }

    private static Result<bool> ReadHandsOffFlag(bool? on, bool? off, string card) =>
        on.HasValue == off.HasValue || off == false
            ? ContextErrors.McpArgumentsInvalid.With($"{CardHandsOff} needs either 'on' (true or false) or 'off' (true), not both (fix: call with {{\"card\": \"{card}\", \"on\": true}})")
            : on ?? false;

    private static Error? SourceError(string? source, string? linearIssue, string? localKey) => source switch
    {
        null => null,
        "linear" when linearIssue is null => ContextErrors.McpArgumentsInvalid.With($"{CardUpsert} with source='linear' needs 'linearIssue' (a Linear issue UUID or linear:issue/<uuid>)"),
        "linear" when localKey is not null => ContextErrors.McpArgumentsInvalid.With($"{CardUpsert} with source='linear' cannot also pass 'localKey'"),
        "local" when linearIssue is not null => ContextErrors.McpArgumentsInvalid.With($"{CardUpsert} with source='local' cannot also pass 'linearIssue'"),
        "linear" or "local" => null,
        _ => ContextErrors.McpArgumentsInvalid.With($"'source' must be 'linear' or 'local', got '{source}' (fix: see {CardUpsert}'s input schema)"),
    };

    private static Result<(BoardCardLinkKind Kind, string Reference)> ReadLinkTarget(IDictionary<string, JsonElement>? arguments)
    {
        (BoardCardLinkKind Kind, string Reference)? found = null;
        foreach (var (name, kind) in _linkKinds)
        {
            var value = McpArguments.OptionalString(CardLink, arguments, name);
            if (value.IsError)
            {
                return value.Error;
            }

            if (value.Value is null)
            {
                continue;
            }

            if (found is not null)
            {
                return ContextErrors.McpArgumentsInvalid.With($"{CardLink} takes exactly one of pr, run, session, branch or evidence");
            }

            found = (kind, value.Value);
        }

        return found ?? (Result<(BoardCardLinkKind, string)>)ContextErrors.McpArgumentsInvalid.With($"{CardLink} needs one of pr, run, session, branch or evidence");
    }

    private static async ValueTask<CallToolResult> CardResult(IServiceProvider services, Result<BoardCardResponse> result, CancellationToken ct)
    {
        if (result.IsSuccess)
        {
            _ = await CatchUp(services, result.Value.Accepted.Sequence, ct).ConfigureAwait(false);
        }

        return McpResults.From(services, result, CardSummary, FencePlan.BoardCard);
    }

    private static string CardSummary(BoardCardResponse r) =>
        string.Create(CultureInfo.InvariantCulture, $"{(r.Changed ? "wrote" : "unchanged")} card {r.Card.Id.Value} ({r.Card.Column}, v{r.Card.Version})");
}
