using Aw.Context.Core.Records;
using Aw.Context.Core.Sources;
using Aw.Context.Infrastructure.Store;
using Aw.Kernel;
using Aw.Kernel.Data;

namespace Aw.Context.Infrastructure.Records;

/// <summary>Many records read in one query (<see cref="SqliteRecordStore"/>, continued).</summary>
internal sealed partial class SqliteRecordStore
{
    public async ValueTask<Result<IReadOnlyList<StoredRecord>>> GetMany(IReadOnlyList<RecordKey> keys, CancellationToken cancellationToken)
    {
        var read = await BeginRead(cancellationToken).ConfigureAwait(false);
        if (read.IsError || read.Value is not { } session)
        {
            return read.IsError ? read.Error : Results.Success<IReadOnlyList<StoredRecord>>([]);
        }

        await using (session.ConfigureAwait(false))
        {
            var json = SqliteLexicalLeg.JsonArray(keys.Select(static k => k.Value));
            var rows = await SqliteQueries.List(session, new SqlStatement(RecordSql.GetMany, c => c.Bind("@keys", json)), RecordMappers.Record, cancellationToken).ConfigureAwait(false);
            if (rows.IsError)
            {
                return ContextDatabase.Translate(rows.Error);
            }

            return Results.Success(rows.Value);   // why: links are one query per record, and no caller of many records reads them
        }
    }
}
