using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Aw.Kernel.Services;
using Aw.Sindri.Features.Boards;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Protocol;

namespace Aw.Sindri.Host.Mcp;

/// <summary>A board's name and icon (issue 6105).</summary>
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
        Description = "Rename a Sindri board.",
        InputSchema = ContextTools.Schema(new JsonObject { ["board"] = BoardIdProp, ["name"] = ContextTools.Property("string", "The board's new name") }, required: ["board", "name"]),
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
        var refused = McpArguments.Only(LayoutUpdate, arguments, "board", "name");
        var board = McpArguments.RequiredString(LayoutUpdate, arguments, "board", "brd_0123456789abcdef");
        var name = McpArguments.RequiredString(LayoutUpdate, arguments, "name", "Platform");
        return McpArguments.FirstError(refused, McpArguments.Failed(board), McpArguments.Failed(name)) is { } error
            ? ValueTask.FromResult(McpResults.Failure(services, error))
            : WriteLayout(services, new SetBoardLayoutRequest(board.Value, Name: name.Value), ct);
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
