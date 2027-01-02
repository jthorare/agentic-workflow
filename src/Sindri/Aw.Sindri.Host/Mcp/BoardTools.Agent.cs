using System.Text.Json;
using System.Text.Json.Nodes;
using Aw.Kernel.Services;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Core.Text;
using Aw.Sindri.Features.WakeCardAgent;
using ModelContextProtocol.Protocol;

namespace Aw.Sindri.Host.Mcp;

internal static partial class BoardTools
{
    /// <summary>card_agent_wake's name.</summary>
    internal const string AgentWake = "card_agent_wake";

    /// <summary>card_agent_get's name.</summary>
    internal const string AgentGet = "card_agent_get";

    private static Tool AgentWakeTool { get; } = new()
    {
        Name = AgentWake,
        Description = "Send text to the agent that belongs to a board card. An agent that runs, a workflow step's too, gets it now or when its turn ends; the answer says 'delivered' or 'queued'. A card with no agent gets one ('started') and an ended agent goes on ('resumed') when you may start it; else the refusal says why. It never starts a second agent beside one.",
        InputSchema = ContextTools.Schema(new JsonObject
        {
            ["card"] = CardIdProp,
            ["pull"] = ContextTools.Property("string", "owner/name#42, in place of card"),
            ["text"] = ContextTools.Property("string", "What the agent is told, up to 4000 characters; left out to only start or resume it"),
            ["repo"] = ContextTools.Property("string", "A repo's name or owner/name, for a card that names none (SND-WAKE-017)"),
            ["requestId"] = ContextTools.Property("string", "Optional lower-case UUID; repeat it to learn what became of a send"),
        }),
        Annotations = new ToolAnnotations { ReadOnlyHint = false, DestructiveHint = false, IdempotentHint = false, OpenWorldHint = false },
    };

    private static Tool AgentGetTool { get; } = new()
    {
        Name = AgentGet,
        Description = "Read the seat of a board card: who works there, where typed text goes ('route') and what waits. It starts nothing. Route 'none' comes with the refusal a send would get. 'lastFailure' says why the last start failed; a wake still works. 'backgroundSince' says since when an idle agent's own background work runs: it goes on by itself, so the card is not free.",
        InputSchema = ContextTools.Schema(new JsonObject { ["card"] = CardIdProp }, required: ["card"]),
        Annotations = new ToolAnnotations { ReadOnlyHint = true, OpenWorldHint = false },
    };

    private static async ValueTask<CallToolResult> CallAgentWake(IServiceProvider services, IDictionary<string, JsonElement>? arguments, CancellationToken ct)
    {
        var refused = McpArguments.Only(AgentWake, arguments, "card", "pull", "text", "requestId", "repo");
        var repo = McpArguments.OptionalString(AgentWake, arguments, "repo");
        var card = McpArguments.OptionalString(AgentWake, arguments, "card");
        var pull = McpArguments.OptionalString(AgentWake, arguments, "pull");
        var text = McpArguments.OptionalString(AgentWake, arguments, "text");
        var requestId = McpArguments.OptionalString(AgentWake, arguments, "requestId");
        if ((refused ?? McpArguments.Failed(card) ?? McpArguments.Failed(pull) ?? McpArguments.Failed(text) ?? McpArguments.Failed(requestId) ?? McpArguments.Failed(repo)) is { } error)
        {
            return McpResults.Failure(services, error);
        }

        var sent = await services.GetRequiredService<IService<WakeCardAgentRequest, WakeCardAgentResponse>>()
            .Handle(new WakeCardAgentRequest(requestId.Value ?? Guid.NewGuid().ToString("D"), "mate", text.Value ?? string.Empty, card.Value, pull.Value) { Repo = repo.Value }, ct).ConfigureAwait(false);
        return McpResults.From(services, sent, static r => $"{r.Outcome} {r.Card.Value}", FencePlan.BoardCard);
    }

    private static async ValueTask<CallToolResult> CallAgentGet(IServiceProvider services, IDictionary<string, JsonElement>? arguments, CancellationToken ct)
    {
        var refused = McpArguments.Only(AgentGet, arguments, "card");
        var card = McpArguments.RequiredString(AgentGet, arguments, "card", "crd_0123456789abcdef");
        if ((refused ?? McpArguments.Failed(card)) is { } error)
        {
            return McpResults.Failure(services, error);
        }

        var read = await services.GetRequiredService<IService<GetCardAgentRequest, CardAgentSeat>>().Handle(new GetCardAgentRequest(card.Value), ct).ConfigureAwait(false);
        return McpResults.From(services, read, static r => $"{r.Occupant} {r.State}{OwnWorkWords.After(r.BackgroundSince)}, route {r.Route}", FencePlan.BoardCard);
    }
}
