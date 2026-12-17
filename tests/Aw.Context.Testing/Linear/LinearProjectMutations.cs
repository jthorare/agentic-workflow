using System.Text.Json.Nodes;
using Aw.Context.Testing.Fakes;

namespace Aw.Context.Testing.Linear;

/// <summary>Runs the project mutations (issue 4980) against the state, with the shapes of Linear's published schema: a project needs a name and a team, a description can't be null (an empty string clears it), a lead and the dates can.</summary>
internal sealed class LinearProjectMutations(LinearStore store, FakeLinearSwitches switches)
{
    public JsonNode Run(GraphQlField field) => field.Name switch
    {
        "projectCreate" => Create(field),
        "projectUpdate" => Update(field),
        _ => Post(field),
    };

    private JsonObject Create(GraphQlField field)
    {
        var input = LinearMutations.Input(field, "ProjectCreateInput");
        var id = ClientId(input, "Project", known => store.Projects.Exists(p => p.Id == known)) ?? store.NewId();
        var teams = (input["teamIds"] as JsonArray ?? []).Select(n => TeamKey((string?)n)).ToList();
        if (teams.Count == 0)
        {
            throw LinearErrors.Invalid("Argument Validation Error", "teamIds must contain at least 1 elements", validationErrors: null);
        }

        return Saved(Apply(new FakeLinearProject(id, LinearMutations.Required(input, "name"), Description: "", Lead: null, StartDate: null, TargetDate: null, teams, store.Now()), input));
    }

    private JsonObject Update(GraphQlField field)
    {
        var id = LinearMutations.Id(field);
        var project = store.FindProject(id) ?? throw LinearErrors.NotFound("Project", id);
        var input = LinearMutations.Input(field, "ProjectUpdateInput");
        return Saved(Apply(project with { UpdatedAt = store.Now() }, input));
    }

    private JsonObject Post(GraphQlField field)
    {
        var input = LinearMutations.Input(field, "ProjectUpdateCreateInput");
        var id = ClientId(input, "ProjectUpdate", known => store.ProjectUpdates.Exists(u => u.Id == known)) ?? store.NewId();
        var projectId = LinearMutations.Required(input, "projectId");
        var project = store.FindProject(projectId) ?? throw LinearErrors.NotFound("Project", projectId);
        var health = LinearMutations.Str(input, "health") ?? "onTrack";
        if (health is not ("onTrack" or "atRisk" or "offTrack"))
        {
            throw FakeRequestException.Invalid($"Value \"{health}\" does not exist in \"ProjectUpdateHealthType\" enum.");
        }

        var update = new FakeLinearProjectUpdate(id, project.Id, health, LinearMutations.Str(input, "body") ?? "", store.Viewer.Name, store.Now());
        store.ProjectUpdates.Add(update);
        return LinearMutations.Payload("projectUpdate", LinearRender.ProjectUpdate(store, update));
    }

    private JsonObject Saved(FakeLinearProject project)
    {
        store.Save(project);
        return LinearMutations.Payload("project", LinearRender.Project(store, project));
    }

    private FakeLinearProject Apply(FakeLinearProject project, JsonObject input)
    {
        if (input.ContainsKey("name"))
        {
            project = project with { Name = LinearMutations.Required(input, "name") };
        }

        if (input.ContainsKey("description"))
        {
            project = project with { Description = LinearMutations.Str(input, "description") ?? throw LinearErrors.Invalid("Argument Validation Error", "description must be a string", validationErrors: null) };
        }

        if (input.ContainsKey("leadId"))
        {
            project = project with { Lead = LinearMutations.NameOf(store.Members, LinearMutations.Str(input, "leadId"), "User") };
        }

        if (input.ContainsKey("startDate"))
        {
            project = project with { StartDate = LinearMutations.Str(input, "startDate") };
        }

        return input.ContainsKey("targetDate") ? project with { TargetDate = LinearMutations.Str(input, "targetDate") } : project;
    }

    private string TeamKey(string? id) => store.Teams.Find(t => t.Id == id)?.Key ?? throw LinearErrors.NotFound("Team", id ?? "");

    private string? ClientId(JsonObject input, string kind, Func<string, bool> exists)
    {
        var id = LinearMutations.Str(input, "id");
        return id is not null && (switches.RepeatClientId || exists(id)) ? throw LinearErrors.DuplicateId(kind, id) : id;
    }
}
