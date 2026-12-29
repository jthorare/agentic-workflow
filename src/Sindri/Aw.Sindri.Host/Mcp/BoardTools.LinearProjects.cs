using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Aw.Kernel.Services;
using Aw.Sindri.Features.LinearIssues;
using ModelContextProtocol.Protocol;

namespace Aw.Sindri.Host.Mcp;

/// <summary>The Linear projects of one team (issue 6102): what linear_team_list leads to.</summary>
internal static partial class BoardTools
{
    /// <summary>linear_project_list's name.</summary>
    internal const string LinearProjectList = "linear_project_list";

    // why: here and not in FencePlan, which is at its size limit
    private static FencePlan LinearTeamProjects => new("sindri:linear", [new("projects[].name"), new("projects[].lead")]);

    // why: expression-bodied, as the other tools of BoardTools are (All reads them from another file)
    private static Tool LinearProjectListTool => new()
    {
        Name = LinearProjectList,
        Description = "List the projects of one Linear team the Sindri profile picks, read from Linear now: each project's key, name, state, lead and link. Names are fenced as untrusted.",
        InputSchema = ContextTools.Schema(new JsonObject { ["team"] = ContextTools.Property("string", "The team's key, e.g. ENG; linear_team_list names them") }, required: ["team"]),
        Annotations = new ToolAnnotations { ReadOnlyHint = true, OpenWorldHint = true },
    };

    private static async ValueTask<CallToolResult> CallLinearProjectList(IServiceProvider services, IDictionary<string, JsonElement>? arguments, CancellationToken ct)
    {
        var refused = McpArguments.Only(LinearProjectList, arguments, "team");
        var team = McpArguments.RequiredString(LinearProjectList, arguments, "team", "ENG");
        if (McpArguments.FirstError(refused, McpArguments.Failed(team)) is { } error)
        {
            return McpResults.Failure(services, error);
        }

        var listed = await services.GetRequiredService<IService<ListLinearTeamProjectsRequest, ListLinearTeamProjectsResponse>>().Handle(new ListLinearTeamProjectsRequest(team.Value), ct).ConfigureAwait(false);
        return McpResults.From(services, listed, static r => string.Create(CultureInfo.InvariantCulture, $"{r.Projects.Count} Linear project(s){(r.More ? ", and more in Linear" : string.Empty)}"), LinearTeamProjects);
    }
}
