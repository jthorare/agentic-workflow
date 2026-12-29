using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Features.LinearConnection;
using ModelContextProtocol.Protocol;

namespace Aw.Sindri.Host.Mcp;

/// <summary>What an agent needs to fill in a card (issue 6102): the card's own fields, and the repos and Linear teams it can point at.</summary>
internal static partial class BoardTools
{
    /// <summary>board_card_details's name.</summary>
    internal const string CardDetails = "board_card_details";

    /// <summary>repo_list's name.</summary>
    internal const string RepoList = "repo_list";

    /// <summary>linear_team_list's name.</summary>
    internal const string LinearTeamList = "linear_team_list";

    // why: expression-bodied, because All reads these from another file of the class, where the order of static initializers is not defined
    private static Tool CardDetailsTool => new()
    {
        Name = CardDetails,
        Description = "Set a board card's title, notes, priority, due date and labels. A field left out stays as it is; an empty text clears it, but a card always keeps a title, and a card from Linear keeps its issue's. They move no card and keep its version. Reads fence them as untrusted.",
        InputSchema = ContextTools.Schema(new JsonObject
        {
            ["card"] = CardIdProp,
            ["title"] = ContextTools.Property("string", "A new title, one line of at most 300 characters"),
            ["notes"] = ContextTools.Property("string", "The card's notes, at most 8000 characters"),
            ["priority"] = ContextTools.Property("string", "A priority word, at most 300 characters"),
            ["due"] = ContextTools.Property("string", "A due date, at most 300 characters"),
            ["labels"] = ContextTools.Property("string", "Labels, at most 300 characters"),
        }, required: ["card"]),
        Annotations = new ToolAnnotations { ReadOnlyHint = false, DestructiveHint = false, IdempotentHint = true, OpenWorldHint = false },
    };

    private static Tool RepoListTool => new()
    {
        Name = RepoList,
        Description = "List the repos of the Sindri profile with each one's name and checkout path. board_create takes a name.",
        InputSchema = ContextTools.Schema([]),
        Annotations = new ToolAnnotations { ReadOnlyHint = true, OpenWorldHint = false },
    };

    private static Tool LinearTeamListTool => new()
    {
        Name = LinearTeamList,
        Description = "List the Linear teams the Sindri profile picks, with each key and name, and where the Linear keys stand. Names are fenced as untrusted.",
        InputSchema = ContextTools.Schema([]),
        Annotations = new ToolAnnotations { ReadOnlyHint = true, OpenWorldHint = false },
    };

    private static async ValueTask<CallToolResult> CallCardDetails(IServiceProvider services, IDictionary<string, JsonElement>? arguments, CancellationToken ct)
    {
        var refused = McpArguments.Only(CardDetails, arguments, "card", "title", "notes", "priority", "due", "labels");
        var card = McpArguments.RequiredString(CardDetails, arguments, "card", "crd_0123456789abcdef");
        var title = McpArguments.OptionalString(CardDetails, arguments, "title");
        var notes = McpArguments.OptionalString(CardDetails, arguments, "notes");
        var priority = McpArguments.OptionalString(CardDetails, arguments, "priority");
        var due = McpArguments.OptionalString(CardDetails, arguments, "due");
        var labels = McpArguments.OptionalString(CardDetails, arguments, "labels");
        if (McpArguments.FirstError(refused, McpArguments.Failed(card), McpArguments.Failed(title), McpArguments.Failed(notes), McpArguments.Failed(priority), McpArguments.Failed(due), McpArguments.Failed(labels)) is { } error)
        {
            return McpResults.Failure(services, error);
        }

        var set = await services.GetRequiredService<IService<SetBoardCardDetailsRequest, BoardCardResponse>>()
            .Handle(new SetBoardCardDetailsRequest(card.Value, notes.Value, priority.Value, due.Value, labels.Value, Title: title.Value), ct).ConfigureAwait(false);
        return await CardResult(services, set, ct).ConfigureAwait(false);
    }

    private static async ValueTask<CallToolResult> CallRepoList(IServiceProvider services, IDictionary<string, JsonElement>? arguments, CancellationToken ct)
    {
        if (McpArguments.Only(RepoList, arguments) is { } refused)
        {
            return McpResults.Failure(services, refused);
        }

        var profile = await services.GetRequiredService<IApprovedProfile>().ForRead(ct).ConfigureAwait(false);
        if (profile.IsError)
        {
            return McpResults.Failure(services, profile.Error);
        }

        var repos = new McpRepoList([.. (profile.Value?.Profile.Repos ?? []).Select(static r => new McpRepo(r.Name, r.Path))]);
        return McpResults.From(services, Kernel.Results.Success(repos), static r => string.Create(CultureInfo.InvariantCulture, $"{r.Repos.Count} repo(s)"));
    }

    private static async ValueTask<CallToolResult> CallLinearTeamList(IServiceProvider services, IDictionary<string, JsonElement>? arguments, CancellationToken ct)
    {
        if (McpArguments.Only(LinearTeamList, arguments) is { } refused)
        {
            return McpResults.Failure(services, refused);
        }

        var read = await services.GetRequiredService<IService<GetLinearConnectionRequest, LinearConnectionView>>().Handle(new GetLinearConnectionRequest(), ct).ConfigureAwait(false);
        return McpResults.From(services, read, static r => string.Create(CultureInfo.InvariantCulture, $"{r.Teams.Count} Linear team(s)"), FencePlan.LinearConnection);
    }
}
