using System.Globalization;
using System.Text.Json;
using Aw.Context.Core;
using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Features.Boards;
using ModelContextProtocol.Protocol;

namespace Aw.Sindri.Host.Mcp;

internal static partial class BoardTools
{
    private static readonly (string Name, BoardCardLinkKind Kind)[] _linkKinds =
        [("pr", BoardCardLinkKind.Pr), ("run", BoardCardLinkKind.Run), ("session", BoardCardLinkKind.Session), ("branch", BoardCardLinkKind.Branch), ("evidence", BoardCardLinkKind.Evidence)];

    private static async ValueTask<CallToolResult> CallCardUpsert(IServiceProvider services, IDictionary<string, JsonElement>? arguments, CancellationToken ct)
    {
        var request = ReadUpsert(arguments);
        if (request.IsError)
        {
            return McpResults.Failure(services, request.Error);
        }

        var upserted = await services.GetRequiredService<IService<UpsertBoardCardRequest, BoardCardResponse>>()
            .Handle(request.Value, ct).ConfigureAwait(false);
        return await CardResult(services, upserted, ct).ConfigureAwait(false);
    }

    private static Result<UpsertBoardCardRequest> ReadUpsert(IDictionary<string, JsonElement>? arguments)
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

        // why: an agent has an issue's key, not its id (issue 6102): a title that is only a key or a link brings that issue in, as in a board's add box
        return new UpsertBoardCardRequest(board.Value, title.Value, linearIssue.Value, issueKey.Value, workspace.Value, localKey.Value, column.Value, pr.Value) { TitleMayNameIssue = source.Value is null };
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

    private static async ValueTask<CallToolResult> CallCardFinish(IServiceProvider services, IDictionary<string, JsonElement>? arguments, CancellationToken ct)
    {
        var refused = McpArguments.Only(CardFinish, arguments, "skill", "outcome", "note");
        var skill = McpArguments.RequiredString(CardFinish, arguments, "skill", "review");
        var outcome = McpArguments.RequiredString(CardFinish, arguments, "outcome", "done");
        var note = McpArguments.OptionalString(CardFinish, arguments, "note");
        if ((refused ?? McpArguments.Failed(skill) ?? McpArguments.Failed(outcome) ?? McpArguments.Failed(note)) is { } error)
        {
            return McpResults.Failure(services, error);
        }

        ColumnReport? report = outcome.Value switch { "done" => ColumnReport.Done, "blocked" => ColumnReport.Blocked, "needs-answer" => ColumnReport.NeedsAnswer, _ => null };
        if (report is not { } said)
        {
            return McpResults.Failure(services, ContextErrors.McpArgumentsInvalid.With($"{CardFinish}: outcome is done, blocked or needs-answer"));
        }

        var finished = await services.GetRequiredService<IService<FinishColumnSkillRequest, FinishColumnSkillResponse>>()
            .Handle(new FinishColumnSkillRequest(skill.Value, said, note.Value), ct).ConfigureAwait(false);
        return McpResults.From(services, finished, static r => r.Line);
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

    private static async ValueTask<CallToolResult> CallCardRemove(IServiceProvider services, IDictionary<string, JsonElement>? arguments, CancellationToken ct)
    {
        var refused = McpArguments.Only(CardRemove, arguments, "card", "restore", "version");
        var card = McpArguments.RequiredString(CardRemove, arguments, "card", "crd_0123456789abcdef");
        var restore = McpArguments.OptionalBool(CardRemove, arguments, "restore");
        var version = McpArguments.OptionalLong(CardRemove, arguments, "version", min: 1);
        if ((refused ?? McpArguments.Failed(card) ?? McpArguments.Failed(restore) ?? McpArguments.Failed(version)) is { } error)
        {
            return McpResults.Failure(services, error);
        }

        var written = await services.GetRequiredService<IService<ArchiveBoardCardRequest, BoardCardResponse>>()
            .Handle(new ArchiveBoardCardRequest(card.Value, restore.Value != true, version.Value), ct).ConfigureAwait(false);
        return await CardResult(services, written, ct).ConfigureAwait(false);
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

        return McpResults.From(services, updated, HandsOffSummary, FencePlan.BoardCard);
    }

    private static string HandsOffSummary(BoardCardHandsOffResponse r)
    {
        var line = string.Create(CultureInfo.InvariantCulture, $"card {r.Card.Id.Value} handsOff={(r.Card.HandsOff ? "on" : "off")} (v{r.Card.Version}, cancelled {r.Cancelled.Count} run(s))");
        if (r.StillRunning.Count > 0)
        {
            line = string.Create(CultureInfo.InvariantCulture, $"{line}; {r.StillRunning.Count} run(s) still running");
        }

        return r.Unread is { Length: > 0 } ? $"{line}; unread: {r.Unread}" : line;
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

    private static string CardSummary(BoardCardResponse r) => r is { Changed: false, Card.Removed: true }
        ? $"card {r.Card.Id.Value} was removed from its board and stays removed (board_card_remove with restore true puts it back)"
        : string.Create(CultureInfo.InvariantCulture, $"{(r.Changed ? "wrote" : "unchanged")} card {r.Card.Id.Value} ({r.Card.Column}, v{r.Card.Version})");
}
