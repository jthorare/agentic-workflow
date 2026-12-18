using Aw.Sindri.Core.Commands;
using Aw.Sindri.Features.LinearIssues;

namespace Aw.Sindri.Host.Catalog;

/// <summary>The Linear project writes (boards spec D5, #4980). Desk class like the other Linear writes; each service refuses every caller but the owner (SND-AUTH-002).</summary>
internal static class LinearProjectRows
{
    internal static IReadOnlyList<CommandRow> All { get; } =
    [
        LinearRows.Row("CreateLinearProject", typeof(CreateLinearProjectRequest), "/sindri/linear/projects", "sindri linear project create <name> --team <key>"),
        LinearRows.Row("ChangeLinearProject", typeof(ChangeLinearProjectRequest), "/sindri/linear/projects/{project}/change", "sindri linear project edit <project> [--name <text>] [--description <text>] [--lead <person>] [--start <day>] [--target <day>]"),
        LinearRows.Row("PostLinearProjectUpdate", typeof(PostLinearProjectUpdateRequest), "/sindri/linear/projects/{project}/updates", "sindri linear project update <project> <text> --health <health>"),
    ];
}
