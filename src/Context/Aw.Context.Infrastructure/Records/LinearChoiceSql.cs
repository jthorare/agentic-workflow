namespace Aw.Context.Infrastructure.Records;

/// <summary>The SQL of the Linear filters' choices (migration 0039_s1l_linear_initiatives). Values are always bound, never formatted in.</summary>
internal static class LinearChoiceSql
{
    internal const string TeamKeys = "SELECT key FROM linear_team ORDER BY key, id";

    internal const string Projects = "SELECT id, name, state, lead_id FROM linear_project ORDER BY name COLLATE NOCASE, name, id";

    internal const string ProjectTeams = "SELECT project_id, team_id FROM linear_project_team ORDER BY project_id, team_id";

    internal const string Initiatives = "SELECT id, name, status, owner_id, parent_id FROM linear_initiative ORDER BY name COLLATE NOCASE, name, id";

    internal const string InitiativeProjects = "SELECT initiative_id, project_id FROM linear_initiative_project ORDER BY initiative_id, project_id";

    internal const string Parts = "SELECT part, synced_at, code FROM linear_lookup_part";

    /// <summary>Removes the teams whose ids aren't in @teams, and the lists of every team that has no row.</summary>
    internal const string KeepTeams =
        "DELETE FROM linear_team WHERE id NOT IN (SELECT value FROM json_each(@teams)); " +
        "DELETE FROM linear_state WHERE team_id NOT IN (SELECT id FROM linear_team); " +
        "DELETE FROM linear_cycle WHERE team_id NOT IN (SELECT id FROM linear_team); " +
        "DELETE FROM linear_member WHERE team_id NOT IN (SELECT id FROM linear_team); " +
        "DELETE FROM linear_label WHERE team_id NOT IN (SELECT id FROM linear_team)";

    internal const string ClearProjects = "DELETE FROM linear_project; DELETE FROM linear_project_team";

    internal const string ClearInitiatives = "DELETE FROM linear_initiative; DELETE FROM linear_initiative_project";

    internal const string ClearParts = "DELETE FROM linear_lookup_part";

    internal const string InsertProject = "INSERT INTO linear_project (id, name, state, lead_id) VALUES (@id, @name, @state, @lead) ON CONFLICT (id) DO UPDATE SET name = excluded.name, state = excluded.state, lead_id = excluded.lead_id";

    internal const string InsertProjectTeams = "INSERT OR IGNORE INTO linear_project_team (project_id, team_id) SELECT @id, value FROM json_each(@links)";

    internal const string InsertInitiative = "INSERT INTO linear_initiative (id, name, status, owner_id, parent_id) VALUES (@id, @name, @status, @owner, @parent) ON CONFLICT (id) DO UPDATE SET name = excluded.name, status = excluded.status, owner_id = excluded.owner_id, parent_id = excluded.parent_id";

    internal const string InsertInitiativeProjects = "INSERT OR IGNORE INTO linear_initiative_project (initiative_id, project_id) SELECT @id, value FROM json_each(@links)";

    internal const string PartRead = "INSERT INTO linear_lookup_part (part, synced_at, code) VALUES (@part, @at, NULL) ON CONFLICT (part) DO UPDATE SET synced_at = excluded.synced_at, code = NULL";

    internal const string PartFailed = "INSERT INTO linear_lookup_part (part, synced_at, code) VALUES (@part, NULL, @code) ON CONFLICT (part) DO UPDATE SET code = excluded.code";
}
