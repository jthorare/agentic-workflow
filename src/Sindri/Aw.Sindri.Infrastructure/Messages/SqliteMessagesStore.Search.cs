using Aw.Kernel;
using Aw.Kernel.Data;
using Aw.Sindri.Core.Messages;
using Microsoft.Data.Sqlite;

namespace Aw.Sindri.Infrastructure.Messages;

/// <summary>Local search over messages_fts and the store's counts (messages spec §8.2, §9.8).</summary>
internal sealed partial class SqliteMessagesStore
{
    public async ValueTask<Result<IReadOnlyList<MessageLine>>> Search(string text, int limit, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (!database.Exists || Fts5Query.Of(text) is not { } match)
        {
            return Array.Empty<MessageLine>();
        }

        return await InRead(session => Translated(SqliteQueries.List(session, new SqlStatement(MessagesReadSql.Search, c => c.Bind("$match", match).Bind("$limit", limit), "search"),
            HitMapper.Instance, cancellationToken)), cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask<Result<MessagesStoreSummary?>> Summary(CancellationToken cancellationToken)
    {
        if (!database.Exists)
        {
            return Results.Success<MessagesStoreSummary?>(value: null);
        }

        var read = await InRead(session => Translated(SqliteQueries.One(session, new SqlStatement(MessagesReadSql.Summary, Bind: null, "summary"), SummaryMapper.Instance, cancellationToken)), cancellationToken).ConfigureAwait(false);
        return read.IsError ? read.Error : Results.Success<MessagesStoreSummary?>(read.Value);
    }

    private sealed class HitMapper : IRowMapper<MessageLine>
    {
        public static readonly HitMapper Instance = new();

        public MessageLine Map(SqliteDataReader reader) => LineMapper.Instance.Map(reader) with { Conversation = reader.GetString(7) };
    }

    private sealed class SummaryMapper : IRowMapper<MessagesStoreSummary>
    {
        public static readonly SummaryMapper Instance = new();

        public MessagesStoreSummary Map(SqliteDataReader reader) => new(reader.GetInt32(0), reader.GetInt32(1), reader.GetInt32(2));
    }
}
