using Aw.Context.Core.Linear;
using Aw.Context.Core.Sources;
using Aw.Context.Infrastructure.Store;
using Aw.Kernel;
using Aw.Kernel.Data;
using Microsoft.Data.Sqlite;

namespace Aw.Context.Infrastructure.Records;

/// <content>The projects, the initiatives and each part's state (migration 0039_s1l_linear_initiatives, issue 5257).</content>
internal sealed partial class SqliteLinearLookupStore
{
    public ValueTask<Result<Unit>> KeepTeams(IReadOnlyList<ExternalId> teams, DateTimeOffset at, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(teams);
        return Write(
            async session => await Exec(session, LinearChoiceSql.KeepTeams, c => c.Bind("@teams", Json(teams)), cancellationToken).ConfigureAwait(false)
                ?? await PartRead(session, LinearLookupPart.Teams, at, cancellationToken).ConfigureAwait(false),
            cancellationToken);
    }

    public ValueTask<Result<Unit>> ReplaceProjects(IReadOnlyList<LinearLookupProject> projects, DateTimeOffset at, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(projects);
        return Write(
            async session =>
            {
                var failure = await Exec(session, LinearChoiceSql.ClearProjects, static _ => { }, cancellationToken).ConfigureAwait(false);
                for (var n = 0; failure is null && n < projects.Count; n++)
                {
                    failure = await Insert(session, projects[n], cancellationToken).ConfigureAwait(false);
                }

                return failure ?? await PartRead(session, LinearLookupPart.Projects, at, cancellationToken).ConfigureAwait(false);
            },
            cancellationToken);
    }

    public ValueTask<Result<Unit>> ReplaceInitiatives(IReadOnlyList<LinearLookupInitiative> initiatives, DateTimeOffset at, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(initiatives);
        return Write(
            async session =>
            {
                var failure = await Exec(session, LinearChoiceSql.ClearInitiatives, static _ => { }, cancellationToken).ConfigureAwait(false);
                for (var n = 0; failure is null && n < initiatives.Count; n++)
                {
                    failure = await Insert(session, initiatives[n], cancellationToken).ConfigureAwait(false);
                }

                return failure ?? await PartRead(session, LinearLookupPart.Initiatives, at, cancellationToken).ConfigureAwait(false);
            },
            cancellationToken);
    }

    public ValueTask<Result<Unit>> KeepFailure(LinearLookupPart part, string code, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(code);
        return Write(session => Exec(session, LinearChoiceSql.PartFailed, c => c.Bind("@part", Word(part)).Bind("@code", code), cancellationToken), cancellationToken);
    }

    public async ValueTask<Result<LinearFilterChoices>> Choices(CancellationToken cancellationToken)
    {
        var readable = await database.Readable(cancellationToken).ConfigureAwait(false);
        if (readable.IsError || readable.Value is not { } sessions)
        {
            return readable.IsError ? readable.Error : LinearFilterChoices.Empty;
        }

        var read = await sessions.BeginRead(cancellationToken).ConfigureAwait(false);
        if (read.IsError)
        {
            return ContextDatabase.Translate(read.Error);
        }

        await using (read.Value.ConfigureAwait(false))
        {
            return await ReadChoices(read.Value, cancellationToken).ConfigureAwait(false);
        }
    }

    // why: the rows of the workspace the old key names go with it; a first key clears nothing, since no other workspace was named before it
    private static async ValueTask<Error?> ClearOtherWorkspace(ISqliteSession session, string urlKey, CancellationToken cancellationToken)
    {
        var stored = await Rows(session, LinearLookupSql.Workspace, KeyMapper, cancellationToken).ConfigureAwait(false);
        if (stored.IsError)
        {
            return stored.Error;
        }

        if (stored.Value.Count == 0 || string.Equals(stored.Value[0], urlKey, StringComparison.Ordinal))
        {
            return null;
        }

        return await Exec(session, LinearChoiceSql.KeepTeams, static c => c.Bind("@teams", Json([])), cancellationToken).ConfigureAwait(false)
            ?? await Exec(session, LinearChoiceSql.ClearProjects, static _ => { }, cancellationToken).ConfigureAwait(false)
            ?? await Exec(session, LinearChoiceSql.ClearInitiatives, static _ => { }, cancellationToken).ConfigureAwait(false)
            ?? await Exec(session, LinearChoiceSql.ClearParts, static _ => { }, cancellationToken).ConfigureAwait(false);
    }

    private static async ValueTask<Error?> Insert(ISqliteSession session, LinearLookupProject project, CancellationToken cancellationToken) =>
        await Exec(session, LinearChoiceSql.InsertProject, c => c.Bind("@id", project.Id.Value).Bind("@name", project.Name).Bind("@state", project.State).Bind("@lead", project.LeadId?.Value), cancellationToken).ConfigureAwait(false)
        ?? await Exec(session, LinearChoiceSql.InsertProjectTeams, c => c.Bind("@id", project.Id.Value).Bind("@links", Json(project.TeamIds)), cancellationToken).ConfigureAwait(false);

    private static async ValueTask<Error?> Insert(ISqliteSession session, LinearLookupInitiative initiative, CancellationToken cancellationToken) =>
        await Exec(session, LinearChoiceSql.InsertInitiative, c => c.Bind("@id", initiative.Id.Value).Bind("@name", initiative.Name).Bind("@status", initiative.Status).Bind("@owner", initiative.OwnerId?.Value).Bind("@parent", initiative.ParentId?.Value), cancellationToken).ConfigureAwait(false)
        ?? await Exec(session, LinearChoiceSql.InsertInitiativeProjects, c => c.Bind("@id", initiative.Id.Value).Bind("@links", Json(initiative.ProjectIds)), cancellationToken).ConfigureAwait(false);

    private static ValueTask<Error?> PartRead(ISqliteSession session, LinearLookupPart part, DateTimeOffset at, CancellationToken cancellationToken) =>
        Exec(session, LinearChoiceSql.PartRead, c => c.Bind("@part", Word(part)).Bind("@at", at), cancellationToken);

    private static async ValueTask<Result<LinearFilterChoices>> ReadChoices(ISqliteSession session, CancellationToken cancellationToken)
    {
        var workspace = await Rows(session, LinearLookupSql.Workspace, KeyMapper, cancellationToken).ConfigureAwait(false);
        var teams = workspace.IsError ? workspace.Error : await ReadTeams(session, cancellationToken).ConfigureAwait(false);
        var projects = teams.IsError ? teams.Error : await ReadProjects(session, cancellationToken).ConfigureAwait(false);
        var initiatives = projects.IsError ? projects.Error : await ReadInitiatives(session, cancellationToken).ConfigureAwait(false);
        var parts = initiatives.IsError ? initiatives.Error : await Rows(session, LinearChoiceSql.Parts, PartMapper, cancellationToken).ConfigureAwait(false);
        return parts.IsError
            ? parts.Error
            : new LinearFilterChoices(
                workspace.Value.Count == 0 ? null : workspace.Value[0],
                teams.Value,
                projects.Value,
                initiatives.Value,
                [.. LinearFilterChoices.Empty.Parts.Select(p => parts.Value.FirstOrDefault(s => s.Part == p.Part) ?? p)]);
    }

    private static async ValueTask<Result<IReadOnlyList<LinearTeamLookups>>> ReadTeams(ISqliteSession session, CancellationToken cancellationToken)
    {
        var keys = await Rows(session, LinearChoiceSql.TeamKeys, KeyMapper, cancellationToken).ConfigureAwait(false);
        if (keys.IsError)
        {
            return keys.Error;
        }

        List<LinearTeamLookups> teams = [];
        foreach (var key in keys.Value)
        {
            var team = await ReadTeam(session, key, cancellationToken).ConfigureAwait(false);
            if (team.IsError)
            {
                return team.Error;
            }

            if (team.Value is { } found)
            {
                teams.Add(found);
            }
        }

        return teams;
    }

    private static async ValueTask<Result<IReadOnlyList<LinearLookupProject>>> ReadProjects(ISqliteSession session, CancellationToken cancellationToken)
    {
        var rows = await Rows(session, LinearChoiceSql.Projects, ProjectMapper, cancellationToken).ConfigureAwait(false);
        var links = rows.IsError ? rows.Error : await Rows(session, LinearChoiceSql.ProjectTeams, LinkMapper, cancellationToken).ConfigureAwait(false);
        if (links.IsError)
        {
            return links.Error;
        }

        var teams = links.Value.ToLookup(static l => l.From, static l => l.To);
        return rows.Value.Select(p => p with { TeamIds = [.. teams[p.Id]] }).ToList();
    }

    private static async ValueTask<Result<IReadOnlyList<LinearLookupInitiative>>> ReadInitiatives(ISqliteSession session, CancellationToken cancellationToken)
    {
        var rows = await Rows(session, LinearChoiceSql.Initiatives, InitiativeMapper, cancellationToken).ConfigureAwait(false);
        var links = rows.IsError ? rows.Error : await Rows(session, LinearChoiceSql.InitiativeProjects, LinkMapper, cancellationToken).ConfigureAwait(false);
        if (links.IsError)
        {
            return links.Error;
        }

        var projects = links.Value.ToLookup(static l => l.From, static l => l.To);
        return rows.Value.Select(i => i with { ProjectIds = [.. projects[i.Id]] }).ToList();
    }

    private static async ValueTask<Result<IReadOnlyList<T>>> Rows<T>(ISqliteSession session, string sql, IRowMapper<T> mapper, CancellationToken cancellationToken)
    {
        var rows = await SqliteQueries.List(session, new SqlStatement(sql), mapper, cancellationToken).ConfigureAwait(false);
        return rows.IsError ? ContextDatabase.Translate(rows.Error) : rows;
    }

    private async ValueTask<Result<Unit>> Write(Func<ISqliteSession, ValueTask<Error?>> write, CancellationToken cancellationToken)
    {
        var writable = await database.Writable(cancellationToken).ConfigureAwait(false);
        if (writable.IsError)
        {
            return writable.Error;
        }

        var begun = await writable.Value.BeginSession(cancellationToken).ConfigureAwait(false);
        if (begun.IsError)
        {
            return ContextDatabase.Translate(begun.Error);
        }

        await using (begun.Value.ConfigureAwait(false))
        {
            if (await write(begun.Value).ConfigureAwait(false) is { } failure)
            {
                return failure;   // the session rolls back when it is disposed uncommitted
            }

            var committed = await begun.Value.Commit(cancellationToken).ConfigureAwait(false);
            database.RestrictFiles();
            return committed.IsError ? ContextDatabase.Translate(committed.Error) : Unit.Value;
        }
    }

    private static string Json(IReadOnlyList<ExternalId> ids) => SqliteLexicalLeg.JsonArray(ids.Select(static i => i.Value));

    private static string Word(LinearLookupPart part) => part switch
    {
        LinearLookupPart.Teams => "teams",
        LinearLookupPart.Projects => "projects",
        LinearLookupPart.Initiatives => "initiatives",
        _ => throw new ArgumentOutOfRangeException(nameof(part), part, "Not a part of the filter choices."),
    };

    private static ExternalId? Id(SqliteDataReader r, int ordinal) => r.IsDBNull(ordinal) ? null : ExternalId.From(r.GetString(ordinal));

    private static IRowMapper<LinearLookupProject> ProjectMapper { get; } = new Mapper<LinearLookupProject>(r => new LinearLookupProject(ExternalId.From(r.GetString(0)), r.GetString(1), r.GetString(2), Id(r, 3), []));

    private static IRowMapper<LinearLookupInitiative> InitiativeMapper { get; } = new Mapper<LinearLookupInitiative>(r => new LinearLookupInitiative(ExternalId.From(r.GetString(0)), r.GetString(1), r.GetString(2), Id(r, 3), Id(r, 4), []));

    private static IRowMapper<(ExternalId From, ExternalId To)> LinkMapper { get; } = new Mapper<(ExternalId From, ExternalId To)>(r => (ExternalId.From(r.GetString(0)), ExternalId.From(r.GetString(1))));

    private static IRowMapper<LinearLookupPartState> PartMapper { get; } = new Mapper<LinearLookupPartState>(r => new LinearLookupPartState(
        Enum.GetValues<LinearLookupPart>().Single(p => string.Equals(Word(p), r.GetString(0), StringComparison.Ordinal)), r.IsDBNull(1) ? null : SqliteRead.GetTimestamp(r, 1), Text(r, 2)));
}
