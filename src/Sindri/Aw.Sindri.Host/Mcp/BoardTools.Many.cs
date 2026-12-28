using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Features.Boards;
using ModelContextProtocol.Protocol;

namespace Aw.Sindri.Host.Mcp;

/// <summary>board_card_add_many: up to 50 new cards in one call (issue 6102).</summary>
internal static partial class BoardTools
{
    /// <summary>board_card_add_many's name.</summary>
    internal const string CardAddMany = "board_card_add_many";

    // why: expression-bodied, because All reads this from another file of the class, where the order of static initializers is not defined
    private static Tool CardAddManyTool => new()
    {
        Name = CardAddMany,
        Description = "Add up to 50 cards to a Sindri board in one call, each with a title and notes. One card that is refused refuses the whole call: the answer names it by its place in the list and no card is added. Send the same key with the same titles again and nothing is added twice. A repeat never changes notes that are there. A title is taken as it is: an issue key in it brings no issue in.",
        InputSchema = ContextTools.Schema(new JsonObject
        {
            ["board"] = BoardIdProp,
            ["key"] = ContextTools.Property("string", "Your key for this call, 1 to 100 characters on one line; repeat it on a retry"),
            ["cards"] = new JsonObject
            {
                ["type"] = "array",
                ["description"] = "The cards, 1 to 50",
                ["items"] = new JsonObject
                {
                    ["type"] = "object",
                    ["additionalProperties"] = false,
                    ["required"] = new JsonArray("title"),
                    ["properties"] = new JsonObject
                    {
                        ["title"] = ContextTools.Property("string", "Card title, 1 to 300 characters on one line"),
                        ["notes"] = ContextTools.Property("string", "The card's notes, at most 8000 characters"),
                    },
                },
                ["maxItems"] = 50,
            },
            ["column"] = ContextTools.Property("string", "The column of the new cards; left out, the board's first"),
        }, required: ["board", "key", "cards"]),
        Annotations = new ToolAnnotations { ReadOnlyHint = false, DestructiveHint = false, IdempotentHint = true, OpenWorldHint = false },
    };

    private static async ValueTask<CallToolResult> CallCardAddMany(IServiceProvider services, IDictionary<string, JsonElement>? arguments, CancellationToken ct)
    {
        var refused = McpArguments.Only(CardAddMany, arguments, "board", "key", "cards", "column");
        var board = McpArguments.RequiredString(CardAddMany, arguments, "board", "brd_0123456789abcdef");
        var key = McpArguments.RequiredString(CardAddMany, arguments, "key", "plan-2027-01-05");
        var column = McpArguments.OptionalString(CardAddMany, arguments, "column");
        var cards = ReadCards(arguments);
        if (McpArguments.FirstError(refused, McpArguments.Failed(board), McpArguments.Failed(key), McpArguments.Failed(column), McpArguments.Failed(cards)) is { } error)
        {
            return McpResults.Failure(services, error);
        }

        var added = await services.GetRequiredService<IService<AddBoardCardsRequest, AddBoardCardsResponse>>()
            .Handle(new AddBoardCardsRequest(board.Value, key.Value, cards.Value, column.Value), ct).ConfigureAwait(false);
        if (added.IsSuccess)
        {
            _ = await CatchUp(services, added.Value.Accepted.Sequence, ct).ConfigureAwait(false);
        }

        return McpResults.From(services, added, static r => string.Create(CultureInfo.InvariantCulture, $"{r.Cards.Count(static c => c.Added)} of {r.Cards.Count} card(s) added"));
    }

    // the writer checks what a card holds; this only reads its shape
    private static Result<IReadOnlyList<NewBoardCard>> ReadCards(IDictionary<string, JsonElement>? arguments)
    {
        if (arguments is null || !arguments.TryGetValue("cards", out var list) || list.ValueKind != JsonValueKind.Array)
        {
            return SindriErrors.InvalidInput.With($"{CardAddMany} needs 'cards', a list such as [{{\"title\":\"Fix the login\"}}]");
        }

        var cards = new List<NewBoardCard>();
        foreach (var item in list.EnumerateArray())
        {
            if (ReadCard(item) is not { } card)
            {
                return SindriErrors.InvalidInput.With(string.Create(CultureInfo.InvariantCulture, $"card {cards.Count + 1}: a card is a 'title' and, if you like, 'notes', both text; no card was added"));
            }

            cards.Add(card);
        }

        return Kernel.Results.Success<IReadOnlyList<NewBoardCard>>(cards);
    }

    private static NewBoardCard? ReadCard(JsonElement item)
    {
        if (item.ValueKind != JsonValueKind.Object || item.EnumerateObject().Any(static p => !(string.Equals(p.Name, "title", StringComparison.Ordinal) || string.Equals(p.Name, "notes", StringComparison.Ordinal)) || p.Value.ValueKind != JsonValueKind.String))
        {
            return null;
        }

        var notes = item.TryGetProperty("notes", out var sent) ? sent.GetString() : null;
        return new NewBoardCard(item.TryGetProperty("title", out var title) ? title.GetString() ?? string.Empty : string.Empty, notes);
    }
}
