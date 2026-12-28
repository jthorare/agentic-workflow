using Aw.Kernel.Data;
using Microsoft.Data.Sqlite;

namespace Aw.Sindri.Infrastructure.Workflow;

/// <summary>Maps a <see cref="WorkflowRunSql.MaxRuns"/> row.</summary>
internal sealed class RunLimitMapper : IRowMapper<RunLimit>
{
    public static readonly RunLimitMapper Instance = new();

    public RunLimit Map(SqliteDataReader reader) => new(reader.IsDBNull(0) ? null : reader.GetInt32(0));
}
