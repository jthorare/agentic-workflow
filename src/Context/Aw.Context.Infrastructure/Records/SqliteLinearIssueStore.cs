using Aw.Context.Core.Linear;
using Aw.Context.Core.Records;
using Aw.Context.Core.Sources;
using Aw.Context.Infrastructure.Store;
using Aw.Kernel;
using Aw.Kernel.Data;
using Microsoft.Data.Sqlite;

namespace Aw.Context.Infrastructure.Records;

/// <summary>
/// The stored Linear issues, their comments and changes read from context.db (migration 0032_s1l_linear_hub, Linear hub spec 2026-11-04 §4.3). Every statement joins the issue's record, so the caller's audience, a tombstone and a withheld
/// record apply to the side tables exactly as they do to the record.
/// </summary>
/// <param name="database">The context database.</param>
internal sealed class SqliteLinearIssueStore(ContextDatabase database) : ILinearIssueStore
{
    private const int MentionCandidates = 1000;
    private const int MostTitles = 1000;

    public async ValueTask<Result<LinearIssuePage>> List(LinearIssueFilter filter, LinearIssueCursor? after, RecordAudience audience, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(audience);
        var limit = Math.Clamp(filter.Limit, 1, LinearIssueFilter.MaxLimit);
        var statement = new SqlStatement(LinearSql.ListIssues, c => Filter(Audience(c, audience), filter)
            .BindAt("@afterAt", after?.UpdatedAt)
            .Bind("@afterKey", after?.Key.Value)
            .Bind("@limit", limit + 1));
        var rows = await Read(statement, IssueMapper, cancellationToken).ConfigureAwait(false);
        if (rows.IsError)
        {
            return rows.Error;
        }

        var page = rows.Value.Take(limit).ToList();   // one more than the limit was asked for: its presence says there is a next page
        var more = rows.Value.Count > limit;
        return new LinearIssuePage(page, more ? new LinearIssueCursor(page[^1].Fields.UpdatedAt, page[^1].Key) : null);
    }

    public async ValueTask<Result<IReadOnlyList<LinearIssueTitle>>> Titles(int limit, RecordAudience audience, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(audience);
        var statement = new SqlStatement(LinearSql.ListTitles, c => Audience(c, audience).Bind("@limit", Math.Clamp(limit, 1, MostTitles)));
        return await Read(statement, TitleMapper, cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask<Result<LinearIssueRow?>> Get(RecordKey key, RecordAudience audience, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(audience);
        var rows = await Read(new SqlStatement(LinearSql.GetIssue, c => Audience(c, audience).Bind("@key", key.Value)), IssueMapper, cancellationToken).ConfigureAwait(false);
        return rows.IsError ? rows.Error : Results.Success(rows.Value.Count == 0 ? null : rows.Value[0]);
    }

    public async ValueTask<Result<LinearIssueDetail?>> Get(LinearIssueKey key, RecordAudience audience, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(audience);
        var rows = await Read(new SqlStatement(LinearSql.GetIssueDetailByIdentifier, c => Audience(c, audience).Bind("@identifier", key.ToString())), DetailMapper, cancellationToken).ConfigureAwait(false);
        if (rows.IsError || rows.Value.Count == 0)
        {
            return rows.IsError ? rows.Error : Results.Success<LinearIssueDetail?>(value: null);
        }

        var (issue, removed) = rows.Value[0];
        var comments = await Read(new SqlStatement(LinearSql.IssueCommentsEvenIfRemoved, c => Audience(c, audience).Bind("@key", issue.Key.Value).Bind("@limit", LinearIssueSide.MaxComments)), LinearRowReads.Comment, cancellationToken).ConfigureAwait(false);
        if (comments.IsError)
        {
            return comments.Error;
        }

        var parent = issue.Fields.ParentId is { } parentId ? await Get(RecordKey.From("linear:issue/" + parentId.Value), audience, cancellationToken).ConfigureAwait(false) : Results.Success<LinearIssueRow?>(value: null);
        if (parent.IsError)
        {
            return parent.Error;
        }

        var named = parent.Value is { } found && LinearIssueKey.Parse(found.Fields.Identifier) is { IsSuccess: true } parsed ? new LinearIssueParent(parsed.Value, found.Title) : null;
        return new LinearIssueDetail(issue, removed, named, comments.Value);
    }

    public async ValueTask<Result<LinearIssueCounts>> Count(LinearIssueFilter filter, RecordAudience audience, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(audience);
        var rows = await Read(new SqlStatement(LinearSql.CountIssues, c => Filter(Audience(c, audience), filter)), CountMapper, cancellationToken).ConfigureAwait(false);
        return rows.IsError ? rows.Error : new LinearIssueCounts(rows.Value.ToDictionary(static r => r.Key, static r => r.Value, StringComparer.Ordinal), rows.Value.Sum(static r => r.Value));
    }

    public async ValueTask<Result<IReadOnlyList<LinearSubtask>>> Subtasks(IReadOnlyList<string> identifiers, RecordAudience audience, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(identifiers);
        ArgumentNullException.ThrowIfNull(audience);
        // why: a card keeps its key as typed ('pay-120'), Linear stores 'PAY-120'
        string[] stored = [.. identifiers.Select(static i => i.ToUpperInvariant())];
        var statement = new SqlStatement(LinearSql.Subtasks, c => Audience(c, audience).Bind("@identifiers", SqliteLexicalLeg.JsonArray(stored)));
        return await Read(statement, SubtaskMapper, cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask<Result<IReadOnlyList<LinearCommentRow>>> Comments(RecordKey key, RecordAudience audience, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(audience);
        return await Read(new SqlStatement(LinearSql.IssueComments, c => Audience(c, audience).Bind("@key", key.Value)), LinearRowReads.Comment, cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask<Result<LinearSince>> Since(DateTimeOffset marker, ExternalId viewer, RecordAudience audience, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(audience);
        var changes = await Read(new SqlStatement(LinearSql.SinceChanges, c => Audience(c, audience).Bind("@marker", marker).Bind("@viewer", viewer.Value)), ChangeMapper, cancellationToken).ConfigureAwait(false);
        var names = changes.IsError ? changes.Error : await Read(new SqlStatement(LinearSql.ViewerNames, c => c.Bind("@viewer", viewer.Value)), NamesMapper, cancellationToken).ConfigureAwait(false);
        var comments = names.IsError ? names.Error : await Read(new SqlStatement(LinearSql.SinceComments, c => Audience(c, audience).Bind("@marker", marker).Bind("@viewer", viewer.Value).Bind("@limit", MentionCandidates)), MentionMapper, cancellationToken).ConfigureAwait(false);
        if (comments.IsError)
        {
            return comments.Error;
        }

        var spellings = names.Value.SelectMany(static n => n).ToList();
        var mentions = comments.Value.Where(m => LinearMentions.Mentions(m.Comment.Body, spellings)).OrderBy(static m => m.Comment.CreatedAt).ThenBy(static m => m.Comment.Id.Value, StringComparer.Ordinal).ToList();
        return new LinearSince(changes.Value, mentions);
    }

    private static SqliteCommand Filter(SqliteCommand command, LinearIssueFilter filter) => command
        .Bind("@team", filter.Team)
        .Bind("@assignee", filter.Assignee?.Value)
        .Bind("@states", filter.StateTypes is { Count: > 0 } types ? SqliteLexicalLeg.JsonArray(types) : null)
        .Bind("@project", filter.Project?.Value)
        .Bind("@cycle", filter.Cycle?.Value);

    private static SqliteCommand Audience(SqliteCommand command, RecordAudience audience) => command
        .Bind("@audiences", SqliteLexicalLeg.JsonArray(audience.Allowed.Select(static k => k.Value)))
        .Bind("@records", SqliteLexicalLeg.JsonArray(audience.Records.Select(static k => k.Value)));

    private async ValueTask<Result<IReadOnlyList<T>>> Read<T>(SqlStatement statement, IRowMapper<T> mapper, CancellationToken cancellationToken)
    {
        var readable = await database.Readable(cancellationToken).ConfigureAwait(false);
        if (readable.IsError || readable.Value is not { } sessions)
        {
            return readable.IsError ? readable.Error : Results.Success<IReadOnlyList<T>>([]);
        }

        var read = await sessions.BeginRead(cancellationToken).ConfigureAwait(false);
        if (read.IsError)
        {
            return ContextDatabase.Translate(read.Error);
        }

        await using (read.Value.ConfigureAwait(false))
        {
            var rows = await SqliteQueries.List(read.Value, statement, mapper, cancellationToken).ConfigureAwait(false);
            return rows.IsError ? ContextDatabase.Translate(rows.Error) : rows;
        }
    }

    private static Mapper<LinearIssueRow> IssueMapper { get; } = new Mapper<LinearIssueRow>(r => new LinearIssueRow(
        RecordKey.From(r.GetString(0)), r.GetString(1), LinearRowReads.Text(r, 2), LinearRowReads.Text(r, 3), LinearRowReads.Text(r, 4), LinearRowReads.At(r, 5), LinearRowReads.At(r, 6),
        TeamOf(LinearRowReads.Text(r, 7)), LinearRowReads.ReadFields(r, 8), LinearRowReads.Text(r, 22)));

    private static IRowMapper<(LinearIssueRow Issue, bool Removed)> DetailMapper { get; } = new Mapper<(LinearIssueRow Issue, bool Removed)>(r => (IssueMapper.Map(r), r.GetInt64(23) == 1));

    private static IRowMapper<LinearIssueTitle> TitleMapper { get; } = new Mapper<LinearIssueTitle>(r => new LinearIssueTitle(
        r.GetString(0), r.GetString(1), LinearRowReads.Text(r, 2), LinearRowReads.Text(r, 3), LinearRowReads.Text(r, 4)));

    private static IRowMapper<LinearSubtask> SubtaskMapper { get; } = new Mapper<LinearSubtask>(r => new LinearSubtask(
        r.GetString(0), r.GetString(1), r.GetString(2), LinearRowReads.Text(r, 3), LinearRowReads.Text(r, 4)));

    private static IRowMapper<KeyValuePair<string, int>> CountMapper { get; } = new Mapper<KeyValuePair<string, int>>(r => new KeyValuePair<string, int>(r.GetString(0), r.GetInt32(1)));

    private static IRowMapper<LinearSinceChange> ChangeMapper { get; } = new Mapper<LinearSinceChange>(r => new LinearSinceChange(
        RecordKey.From(r.GetString(0)), r.GetString(1), r.GetString(2), LinearRowReads.Id(r, 3), LinearRowReads.Id(r, 4), SqliteRead.GetTimestamp(r, 5), r.GetString(6), LinearRowReads.Text(r, 7), LinearRowReads.Text(r, 8)));

    private static IRowMapper<LinearSinceMention> MentionMapper { get; } = new Mapper<LinearSinceMention>(r =>
        new LinearSinceMention(RecordKey.From(r.GetString(5)), r.GetString(6), LinearRowReads.ReadComment(r, 0)));

    private static IRowMapper<string[]> NamesMapper { get; } = new Mapper<string[]>(r => [r.GetString(0), LinearRowReads.Text(r, 1) ?? string.Empty]);

    // why: the feed gives an issue the audience 'linear:<team key>'; any other audience has no team to name
    private static string? TeamOf(string? audience) => audience is not null && audience.StartsWith("linear:", StringComparison.Ordinal) ? audience["linear:".Length..] : null;

    private sealed class Mapper<T>(Func<SqliteDataReader, T> map) : IRowMapper<T>
    {
        public T Map(SqliteDataReader reader) => map(reader);
    }
}
