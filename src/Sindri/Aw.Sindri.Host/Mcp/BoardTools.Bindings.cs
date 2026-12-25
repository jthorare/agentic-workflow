using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Aw.Context.Core;
using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Features.Boards;
using ModelContextProtocol.Protocol;

namespace Aw.Sindri.Host.Mcp;

internal static partial class BoardTools
{
    /// <summary>board_bindings_list's name.</summary>
    internal const string BindingsList = "board_bindings_list";

    /// <summary>board_binding_save's name.</summary>
    internal const string BindingSave = "board_binding_save";

    /// <summary>board_binding_set_state's name.</summary>
    internal const string BindingSetState = "board_binding_set_state";

    /// <summary>board_settings_update's name.</summary>
    internal const string SettingsUpdate = "board_settings_update";

    internal const string SetIcon = "board_set_icon";

    private static Tool SetIconTool { get; } = new()
    {
        Name = SetIcon,
        Description = "Set or clear a Sindri board's icon (an emoji or short symbol, up to 16 characters; omit or pass empty string to clear).",
        InputSchema = ContextTools.Schema(new JsonObject { ["board"] = BoardIdProp, ["icon"] = ContextTools.Property("string", "Emoji or short symbol up to 16 characters; omit or pass empty string to clear") }, required: ["board"]),
        Annotations = new ToolAnnotations { ReadOnlyHint = false, DestructiveHint = false, IdempotentHint = true, OpenWorldHint = false },
    };

    internal const string LayoutUpdate = "board_layout_update";

    private static Tool LayoutUpdateTool { get; } = new()
    {
        Name = LayoutUpdate,
        Description = "Rename a Sindri board and/or set its columns. 'columns' is the whole new list in order; name a column's old and new name in 'renames' so its cards, history and workflows follow. A column with cards or a workflow can't be removed.",
        InputSchema = ContextTools.Schema(
            new JsonObject
            {
                ["board"] = BoardIdProp,
                ["name"] = ContextTools.Property("string", "The board's new name"),
                ["columns"] = new JsonObject { ["type"] = "array", ["items"] = new JsonObject { ["type"] = "string" }, ["description"] = "Every column of the board, in order" },
                ["renames"] = new JsonObject { ["type"] = "object", ["additionalProperties"] = new JsonObject { ["type"] = "string" }, ["description"] = "Old column name to new column name" },
            },
            required: ["board"]),
        Annotations = new ToolAnnotations { ReadOnlyHint = false, DestructiveHint = false, IdempotentHint = true, OpenWorldHint = false },
    };

    /// <summary>board_archive's name.</summary>
    internal const string Archive = "board_archive";

    private static async ValueTask<CallToolResult> CallBindingsList(IServiceProvider services, IDictionary<string, JsonElement>? arguments, CancellationToken ct)
    {
        if (McpArguments.Only(BindingsList, arguments, ["board", .. McpArguments.PageNames]) is { } refused)
        {
            return McpResults.Failure(services, refused);
        }

        var page = McpArguments.ReadPage(arguments);
        var board = McpArguments.RequiredString(BindingsList, arguments, "board", "brd_0123456789abcdef");
        if ((McpArguments.Failed(page) ?? McpArguments.Failed(board)) is { } error)
        {
            return McpResults.Failure(services, error);
        }

        var read = await services.GetRequiredService<IService<ListBoardBindingsRequest, ListBoardBindingsResponse>>()
            .Handle(new ListBoardBindingsRequest(board.Value), ct).ConfigureAwait(false);
        return McpResults.From(services, read, static r => string.Create(CultureInfo.InvariantCulture, $"board {r.Board.Value}: autoMove={(r.AutoMove ? "on" : "off")}, {r.Bindings.Count} binding(s)"), FencePlan.BoardBindings, page.Value);
    }

    private static async ValueTask<CallToolResult> CallBindingSave(IServiceProvider services, IDictionary<string, JsonElement>? arguments, CancellationToken ct)
    {
        var request = ReadSaveBinding(arguments);
        if (request.IsError)
        {
            return McpResults.Failure(services, request.Error);
        }

        var saved = await services.GetRequiredService<IService<SaveBoardBindingRequest, BoardBindingResponse>>()
            .Handle(request.Value, ct).ConfigureAwait(false);
        if (saved.IsSuccess)
        {
            _ = await CatchUp(services, saved.Value.Sequence, ct).ConfigureAwait(false);
        }

        return McpResults.From(services, saved, static r => string.Create(CultureInfo.InvariantCulture, $"saved binding {r.Binding.Id.Value}: {r.Binding.Column} ({r.Binding.Event}) -> {r.Binding.Workflow.Value}@{r.Binding.WorkflowRevision} (r{r.Binding.Revision})"), FencePlan.BoardBinding);
    }

    private static Result<SaveBoardBindingRequest> ReadSaveBinding(IDictionary<string, JsonElement>? arguments)
    {
        var refused = McpArguments.Only(BindingSave, arguments, "board", "column", "event", "workflow", "actionName", "outcomeDestination", "id", "hasIssue", "hasPr", "issueKeyPrefix", "sourceKind", "titleContains");
        var board = McpArguments.RequiredString(BindingSave, arguments, "board", "brd_0123456789abcdef");
        var column = McpArguments.RequiredString(BindingSave, arguments, "column", "In Progress");
        var ev = McpArguments.RequiredString(BindingSave, arguments, "event", "enter");
        var workflow = McpArguments.RequiredString(BindingSave, arguments, "workflow", "bug-to-pr");
        var actionName = McpArguments.OptionalString(BindingSave, arguments, "actionName");
        var outcome = McpArguments.OptionalString(BindingSave, arguments, "outcomeDestination");
        var id = McpArguments.OptionalString(BindingSave, arguments, "id");
        var filter = ReadBindingFilter(arguments);
        if (McpArguments.FirstError(refused, McpArguments.Failed(board), McpArguments.Failed(column), McpArguments.Failed(ev), McpArguments.Failed(workflow), McpArguments.Failed(actionName), McpArguments.Failed(outcome), McpArguments.Failed(id), McpArguments.Failed(filter)) is { } error)
        {
            return error;
        }

        return new SaveBoardBindingRequest(board.Value, column.Value, ev.Value, workflow.Value, actionName.Value, filter.Value, InputMap: null, outcome.Value, id.Value);
    }

    private static Result<BoardBindingFilter?> ReadBindingFilter(IDictionary<string, JsonElement>? arguments)
    {
        var hasIssue = McpArguments.OptionalBool(BindingSave, arguments, "hasIssue");
        var hasPr = McpArguments.OptionalBool(BindingSave, arguments, "hasPr");
        var issueKeyPrefix = McpArguments.OptionalString(BindingSave, arguments, "issueKeyPrefix");
        var sourceKind = McpArguments.OptionalString(BindingSave, arguments, "sourceKind");
        var titleContains = McpArguments.OptionalString(BindingSave, arguments, "titleContains");
        if (McpArguments.FirstError(McpArguments.Failed(hasIssue), McpArguments.Failed(hasPr), McpArguments.Failed(issueKeyPrefix), McpArguments.Failed(sourceKind), McpArguments.Failed(titleContains)) is { } error)
        {
            return error;
        }

        return hasIssue.Value is null && hasPr.Value is null && issueKeyPrefix.Value is null && sourceKind.Value is null && titleContains.Value is null
            ? Kernel.Results.Success<BoardBindingFilter?>(value: null)
            : new BoardBindingFilter(hasIssue.Value, hasPr.Value, issueKeyPrefix.Value, sourceKind.Value, titleContains.Value);
    }

    private static async ValueTask<CallToolResult> CallBindingSetState(IServiceProvider services, IDictionary<string, JsonElement>? arguments, CancellationToken ct)
    {
        var refused = McpArguments.Only(BindingSetState, arguments, "board", "binding", "paused", "disabled");
        var board = McpArguments.RequiredString(BindingSetState, arguments, "board", "brd_0123456789abcdef");
        var binding = McpArguments.RequiredString(BindingSetState, arguments, "binding", "bnd_0123456789abcdef");
        var paused = McpArguments.OptionalBool(BindingSetState, arguments, "paused");
        var disabled = McpArguments.OptionalBool(BindingSetState, arguments, "disabled");
        if (McpArguments.FirstError(refused, McpArguments.Failed(board), McpArguments.Failed(binding), McpArguments.Failed(paused), McpArguments.Failed(disabled)) is { } error)
        {
            return McpResults.Failure(services, error);
        }

        var updated = await services.GetRequiredService<IService<SetBoardBindingStateRequest, BoardBindingResponse>>()
            .Handle(new SetBoardBindingStateRequest(board.Value, binding.Value, paused.Value ?? false, disabled.Value ?? false), ct).ConfigureAwait(false);
        if (updated.IsSuccess)
        {
            _ = await CatchUp(services, updated.Value.Sequence, ct).ConfigureAwait(false);
        }

        return McpResults.From(services, updated, static r => string.Create(CultureInfo.InvariantCulture, $"binding {r.Binding.Id.Value}: paused={(r.Binding.Paused ? "true" : "false")}, disabled={(r.Binding.Disabled ? "true" : "false")} (r{r.Binding.Revision})"), FencePlan.BoardBinding);
    }

    private static async ValueTask<CallToolResult> CallSettingsUpdate(IServiceProvider services, IDictionary<string, JsonElement>? arguments, CancellationToken ct)
    {
        var refused = McpArguments.Only(SettingsUpdate, arguments, "board", "autoMove");
        var board = McpArguments.RequiredString(SettingsUpdate, arguments, "board", "brd_0123456789abcdef");
        var autoMove = McpArguments.OptionalBool(SettingsUpdate, arguments, "autoMove");
        if (McpArguments.FirstError(refused, McpArguments.Failed(board), McpArguments.Failed(autoMove)) is { } error)
        {
            return McpResults.Failure(services, error);
        }

        if (autoMove.Value is not { } flag)
        {
            return McpResults.Failure(services, ContextErrors.McpArgumentsInvalid.With($"{SettingsUpdate} needs 'autoMove' (true or false) (fix: call with {{\"board\": \"{board.Value}\", \"autoMove\": true}})"));
        }

        var updated = await services.GetRequiredService<IService<SetBoardSettingsRequest, BoardSettingsResponse>>()
            .Handle(new SetBoardSettingsRequest(board.Value, flag), ct).ConfigureAwait(false);
        if (updated.IsSuccess)
        {
            _ = await CatchUp(services, updated.Value.Sequence, ct).ConfigureAwait(false);
        }

        return McpResults.From(services, updated, static r => string.Create(CultureInfo.InvariantCulture, $"board {r.Board.Id.Value} autoMove={(r.Board.AutoMove ? "on" : "off")} (seq {r.Sequence})"), FencePlan.BoardCreated);
    }

    private static async ValueTask<CallToolResult> CallSetIcon(IServiceProvider services, IDictionary<string, JsonElement>? arguments, CancellationToken ct)
    {
        var refused = McpArguments.Only(SetIcon, arguments, "board", "icon");
        var board = McpArguments.RequiredString(SetIcon, arguments, "board", "brd_0123456789abcdef");
        var icon = McpArguments.OptionalString(SetIcon, arguments, "icon");
        if (McpArguments.FirstError(refused, McpArguments.Failed(board), McpArguments.Failed(icon)) is { } error) { return McpResults.Failure(services, error); }
        var updated = await services.GetRequiredService<IService<SetBoardLayoutRequest, BoardSettingsResponse>>().Handle(new SetBoardLayoutRequest(board.Value, Icon: icon.Value, SetIcon: true), ct).ConfigureAwait(false);
        if (updated.IsSuccess) { _ = await CatchUp(services, updated.Value.Sequence, ct).ConfigureAwait(false); }
        return McpResults.From(services, updated, static r => string.Create(CultureInfo.InvariantCulture, $"board {r.Board.Id.Value} icon {(r.Board.Icon is null ? "cleared" : "updated")} (seq {r.Sequence})"), FencePlan.BoardCreated);
    }

    private static async ValueTask<CallToolResult> CallLayoutUpdate(IServiceProvider services, IDictionary<string, JsonElement>? arguments, CancellationToken ct)
    {
        var refused = McpArguments.Only(LayoutUpdate, arguments, "board", "name", "columns", "renames");
        var board = McpArguments.RequiredString(LayoutUpdate, arguments, "board", "brd_0123456789abcdef");
        var name = McpArguments.OptionalString(LayoutUpdate, arguments, "name");
        var columns = McpArguments.OptionalStringList(LayoutUpdate, arguments, "columns");
        var renames = McpArguments.OptionalStringMap(LayoutUpdate, arguments, "renames");
        if (McpArguments.FirstError(refused, McpArguments.Failed(board), McpArguments.Failed(name), McpArguments.Failed(columns), McpArguments.Failed(renames)) is { } error) { return McpResults.Failure(services, error); }
        var request = new SetBoardLayoutRequest(board.Value, Columns: columns.Value, Renames: renames.Value, Name: name.Value);
        var updated = await services.GetRequiredService<IService<SetBoardLayoutRequest, BoardSettingsResponse>>().Handle(request, ct).ConfigureAwait(false);
        if (updated.IsSuccess) { _ = await CatchUp(services, updated.Value.Sequence, ct).ConfigureAwait(false); }
        return McpResults.From(services, updated, static r => string.Create(CultureInfo.InvariantCulture, $"board {r.Board.Id.Value} updated (seq {r.Sequence})"), FencePlan.BoardCreated);
    }

    private static async ValueTask<CallToolResult> CallArchive(IServiceProvider services, IDictionary<string, JsonElement>? arguments, CancellationToken ct)
    {
        var refused = McpArguments.Only(Archive, arguments, "board", "archived");
        var board = McpArguments.RequiredString(Archive, arguments, "board", "brd_0123456789abcdef");
        var archived = McpArguments.OptionalBool(Archive, arguments, "archived");
        if (McpArguments.FirstError(refused, McpArguments.Failed(board), McpArguments.Failed(archived)) is { } error)
        {
            return McpResults.Failure(services, error);
        }

        var flag = archived.Value ?? true;
        var updated = await services.GetRequiredService<IService<ArchiveBoardRequest, ArchiveBoardResponse>>()
            .Handle(new ArchiveBoardRequest(board.Value, flag), ct).ConfigureAwait(false);
        if (updated.IsSuccess)
        {
            _ = await CatchUp(services, updated.Value.Sequence, ct).ConfigureAwait(false);
        }

        return McpResults.From(services, updated, static r => string.Create(CultureInfo.InvariantCulture, $"board {r.Board.Id.Value} {(r.Board.Archived ? "archived" : "restored")} (seq {r.Sequence})"), FencePlan.BoardCreated);
    }
}
