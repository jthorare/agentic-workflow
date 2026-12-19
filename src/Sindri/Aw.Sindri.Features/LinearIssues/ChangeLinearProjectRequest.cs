using System.Text.Json;
using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.LinearIssues;

/// <summary>Edit a Linear project (POST /sindri/linear/projects/{project}/change; boards spec D5, #4980): desk class, the owner's only.</summary>
/// <param name="Project">The project's Linear id, or the id at the end of its url.</param>
/// <param name="Opened">The values a form opened with (field name to value), as GET /sindri/linear/projects/{project} read them live, each compared with Linear's before anything is sent; a field left out is not compared. The lead is compared by Linear id.</param>
/// <param name="Set">The new values. Names: name, description, lead (a member's Linear id or whole name), startDate, targetDate; null clears every field but the name.</param>
internal sealed record ChangeLinearProjectRequest(string Project, IReadOnlyDictionary<string, JsonElement> Opened, IReadOnlyDictionary<string, JsonElement> Set) : ICommand<LinearProjectChangeResult>;
