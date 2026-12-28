using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Features.Boards;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Protocol;

namespace Aw.Sindri.Host.Mcp;

/// <summary>A board's name, columns and icon (issue 6105).</summary>
internal static partial class BoardTools
{
    /// <summary>board_set_icon's name.</summary>
    internal const string SetIcon = "board_set_icon";

    /// <summary>board_layout_update's name.</summary>
    internal const string LayoutUpdate = "board_layout_update";

    private static Tool SetIconTool { get; } = new()
    {
        Name = SetIcon,
        Description = "Set or clear a Sindri board's icon (an emoji or short symbol, up to 4 characters or emoji; omit or pass empty string to clear).",
        InputSchema = ContextTools.Schema(new JsonObject { ["board"] = BoardIdProp, ["icon"] = ContextTools.Property("string", "Emoji or short symbol up to 4 characters or emoji; omit or pass empty string to clear") }, required: ["board"]),
        Annotations = new ToolAnnotations { ReadOnlyHint = false, DestructiveHint = false, IdempotentHint = true, OpenWorldHint = false },
    };

    private static Tool LayoutUpdateTool { get; } = new()
    {
        Name = LayoutUpdate,
        Description = "Rename a Sindri board, or one of its columns (rename_column with to). A renamed column keeps its place, cards and rules. Sindri moves cards into Backlog, To Do, In Progress, Drafts, In Review and Done by name, so a renamed one of these gets no automatic moves.",
        InputSchema = ContextTools.Schema(new JsonObject { ["board"] = BoardIdProp, ["name"] = ContextTools.Property("string", "The board's new name"), ["rename_column"] = ContextTools.Property("string", "The column to rename"), ["to"] = ContextTools.Property("string", "The column's new name; goes with rename_column") }, required: ["board"]),
        Annotations = new ToolAnnotations { ReadOnlyHint = false, DestructiveHint = false, IdempotentHint = true, OpenWorldHint = false },
    };

    private static ValueTask<CallToolResult> CallSetIcon(IServiceProvider services, IDictionary<string, JsonElement>? arguments, CancellationToken ct)
    {
        var refused = McpArguments.Only(SetIcon, arguments, "board", "icon");
        var board = McpArguments.RequiredString(SetIcon, arguments, "board", "brd_0123456789abcdef");
        var icon = McpArguments.OptionalString(SetIcon, arguments, "icon");
        return McpArguments.FirstError(refused, McpArguments.Failed(board), McpArguments.Failed(icon)) is { } error
            ? ValueTask.FromResult(McpResults.Failure(services, error))
            : WriteLayout(services, new SetBoardLayoutRequest(board.Value, Icon: icon.Value, SetIcon: true), ct);
    }

    private static ValueTask<CallToolResult> CallLayoutUpdate(IServiceProvider services, IDictionary<string, JsonElement>? arguments, CancellationToken ct)
    {
        var refused = McpArguments.Only(LayoutUpdate, arguments, "board", "name", "rename_column", "to");
        var board = McpArguments.RequiredString(LayoutUpdate, arguments, "board", "brd_0123456789abcdef");
        var name = McpArguments.OptionalString(LayoutUpdate, arguments, "name");
        var from = McpArguments.OptionalString(LayoutUpdate, arguments, "rename_column");
        var to = McpArguments.OptionalString(LayoutUpdate, arguments, "to");
        if (McpArguments.FirstError(refused, McpArguments.Failed(board), McpArguments.Failed(name), McpArguments.Failed(from), McpArguments.Failed(to)) is { } error)
        {
            return ValueTask.FromResult(McpResults.Failure(services, error));
        }

        if ((from.Value is null) != (to.Value is null))
        {
            return ValueTask.FromResult(McpResults.Failure(services, SindriErrors.InvalidInput.With("rename_column and to go together")));
        }

        var column = from.Value is { } old && to.Value is { } renamed ? new BoardColumnRename(old, renamed) : null;
        return WriteLayout(services, new SetBoardLayoutRequest(board.Value, Name: name.Value) { Column = column }, ct);
    }

    private static async ValueTask<CallToolResult> WriteLayout(IServiceProvider services, SetBoardLayoutRequest request, CancellationToken ct)
    {
        var updated = await services.GetRequiredService<IService<SetBoardLayoutRequest, BoardSettingsResponse>>().Handle(request, ct).ConfigureAwait(false);
        if (updated.IsSuccess)
        {
            _ = await CatchUp(services, updated.Value.Sequence, ct).ConfigureAwait(false);
        }

        return McpResults.From(services, updated, static r => string.Create(CultureInfo.InvariantCulture, $"board {r.Board.Id.Value} updated (seq {r.Sequence})"), FencePlan.BoardCreated);
    }
}
