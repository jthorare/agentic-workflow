using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Features.LinearIssues;

namespace Aw.Sindri.Host.Catalog;

/// <summary>The Linear project writes (boards spec D5, #4980). Desk class like the other Linear writes; each service refuses every caller but the owner (SND-AUTH-002).</summary>
internal static class LinearProjectRows
{
    internal static IReadOnlyList<CommandRow> All { get; } =
    [
        Row("CreateLinearProject", typeof(CreateLinearProjectRequest), "/sindri/linear/projects", "sindri linear project create <name> --team <key>"),
        Row("ChangeLinearProject", typeof(ChangeLinearProjectRequest), "/sindri/linear/projects/{project}/change", "sindri linear project edit <project> [--name <text>] [--description <text>] [--lead <person>] [--start <day>] [--target <day>]"),
        Row("PostLinearProjectUpdate", typeof(PostLinearProjectUpdateRequest), "/sindri/linear/projects/{project}/updates", "sindri linear project update <project> <text> --health <health>"),
    ];

    private static CommandRow Row(string action, Type request, string route, string cli) =>
        new(ActionId.From(action), request, Variant: null, ActionClass.Desk, ServiceGrants: [],
            NeedsTerminal: false, SelfAudited: false, Destructive: false, ReadsViews: false, Shortcut: null,
            "POST", route, ShellRows.Form(cli), "ready");
}
