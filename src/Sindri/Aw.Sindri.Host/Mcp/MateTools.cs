using Aw.Sindri.Contracts.Routes;
using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Text;
using Aw.Sindri.Features.Mate;
using ModelContextProtocol.Protocol;

namespace Aw.Sindri.Host.Mcp;

/// <summary>The mate_ask* MCP tools (issue 6109): a card's agent asks the home Mate once and receives its answer, with no right granted.</summary>
internal static class MateTools
{
    internal const string Ask = McpToolNames.MateAsk;
    internal const string AskGet = "mate_ask_get";
    internal const string AskAnswer = "mate_ask_answer";

    private static Tool AskTool { get; } = new()
    {
        Name = Ask,
        Description = "Ask the home Mate a question from a card's agent once and wait for its answer, with no right granted. Repeat the same requestId to wait again without asking twice. Question and answer are fenced as untrusted data.",
        InputSchema = ContextTools.Schema(new JsonObject
        {
            ["card"] = ContextTools.Property("string", "The asking card's id, e.g. crd_0123456789abcdef"),
            ["question"] = ContextTools.Property("string", "The question for the home Mate, 1 to 4000 characters"),
            ["requestId"] = ContextTools.Property("string", "Optional lower-case UUID version 7; repeat it to keep waiting without asking twice"),
            ["timeoutSeconds"] = ContextTools.Property("integer", "Seconds to wait for the answer, 0 to 600 (default 120)", minimum: 0),
        }, required: ["card", "question"]),
        Annotations = new ToolAnnotations { ReadOnlyHint = false, DestructiveHint = false, IdempotentHint = true, OpenWorldHint = false },
    };

    private static Tool AskGetTool { get; } = new()
    {
        Name = AskGet,
        Description = "Read a card agent's question to the home Mate and its answer. Both texts are untrusted data and fenced in structuredContent.",
        InputSchema = ContextTools.Schema(new JsonObject { ["id"] = ContextTools.Property("string", "The ask's lower-case UUID version 7") }, required: ["id"]),
        Annotations = new ToolAnnotations { ReadOnlyHint = true, OpenWorldHint = false },
    };

    private static Tool AskAnswerTool { get; } = new()
    {
        Name = AskAnswer,
        Description = "Answer a card agent's question to the home Mate. Only the home Mate or the owner may call this.",
        InputSchema = ContextTools.Schema(new JsonObject { ["id"] = ContextTools.Property("string", "The ask's lower-case UUID version 7"), ["answer"] = ContextTools.Property("string", "The answer text, 1 to 16000 characters") }, required: ["id", "answer"]),
        Annotations = new ToolAnnotations { ReadOnlyHint = false, DestructiveHint = false, IdempotentHint = true, OpenWorldHint = false },
    };

    // after the tools it lists: static initializers run in the order they are written
    internal static IReadOnlyList<Tool> All { get; } = [AskTool, AskGetTool, AskAnswerTool];

    internal static ValueTask<CallToolResult> Call(string name, IServiceProvider services, IDictionary<string, JsonElement>? arguments, CancellationToken ct) => name switch
    {
        Ask => CallAsk(services, arguments, ct),
        AskGet => CallGet(services, arguments, ct),
        AskAnswer => CallAnswer(services, arguments, ct),
        _ => throw new UnreachableException($"MateTools has no handler for '{name}'"),
    };

    private static async ValueTask<CallToolResult> CallAsk(IServiceProvider services, IDictionary<string, JsonElement>? arguments, CancellationToken ct)
    {
        var (refused, card, question, requestId, timeout) = (
            McpArguments.Only(Ask, arguments, "card", "question", "requestId", "timeoutSeconds"),
            McpArguments.RequiredString(Ask, arguments, "card", "crd_0123456789abcdef"),
            McpArguments.RequiredString(Ask, arguments, "question", "Which board owns acme/api?"),
            McpArguments.OptionalString(Ask, arguments, "requestId"),
            McpArguments.OptionalLong(Ask, arguments, "timeoutSeconds", 0, AskMateRequest.MaxTimeoutSeconds));
        if ((refused ?? McpArguments.Failed(card) ?? McpArguments.Failed(question) ?? McpArguments.Failed(requestId) ?? McpArguments.Failed(timeout)) is { } error)
        {
            return McpResults.Failure(services, error);
        }

        var id = requestId.Value ?? Guid.CreateVersion7(services.GetRequiredService<TimeProvider>().GetUtcNow()).ToString("D");
        return McpResults.From(services, await services.GetRequiredService<IService<AskMateRequest, MateAskView>>().Handle(new AskMateRequest(id, card.Value, question.Value, (int?)timeout.Value), ct).ConfigureAwait(false), static r => $"ask {r.Id.Value}: {r.Status}", FencePlan.MateAsk);
    }

    private static async ValueTask<CallToolResult> CallGet(IServiceProvider services, IDictionary<string, JsonElement>? arguments, CancellationToken ct)
    {
        var (refused, id) = (McpArguments.Only(AskGet, arguments, "id"), McpArguments.RequiredString(AskGet, arguments, "id", "0193f000-0000-7000-8000-000000000001"));
        return (refused ?? McpArguments.Failed(id)) is { } error
            ? McpResults.Failure(services, error)
            : McpResults.From(services, await services.GetRequiredService<IService<GetMateAskRequest, MateAskView>>().Handle(new GetMateAskRequest(id.Value), ct).ConfigureAwait(false), static r => $"ask {r.Id.Value}: {r.Status}", FencePlan.MateAsk);
    }

    private static async ValueTask<CallToolResult> CallAnswer(IServiceProvider services, IDictionary<string, JsonElement>? arguments, CancellationToken ct)
    {
        var (refused, id, answer) = (McpArguments.Only(AskAnswer, arguments, "id", "answer"), McpArguments.RequiredString(AskAnswer, arguments, "id", "0193f000-0000-7000-8000-000000000001"), McpArguments.RequiredString(AskAnswer, arguments, "answer", "The API board owns acme/api."));
        return (refused ?? McpArguments.Failed(id) ?? McpArguments.Failed(answer)) is { } error
            ? McpResults.Failure(services, error)
            : McpResults.From(services, await services.GetRequiredService<IService<AnswerMateAskRequest, MateAskView>>().Handle(new AnswerMateAskRequest(id.Value, answer.Value), ct).ConfigureAwait(false), static r => $"ask {r.Id.Value}: {r.Status}", FencePlan.MateAsk);
    }
}
