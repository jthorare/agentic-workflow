using Aw.Context.Core;
using Aw.Context.Core.Records;
using Aw.Context.Core.Sources;
using Aw.Context.Infrastructure.Store;
using Aw.Kernel;
using Aw.Kernel.Data;

namespace Aw.Context.Infrastructure.Records;

/// <summary>The pick of the pull requests a sync tick reads again (#4645).</summary>
internal sealed partial class SqliteRecordStore
{
    public async ValueTask<Result<IReadOnlyList<RecordKey>>> DueForReread(SourceId source, DateTimeOffset staleBefore, int limit, CancellationToken cancellationToken)
    {
        if (limit is < 1 or > 1000)
        {
            return ContextErrors.QueryInvalid.With("a pick returns 1 to 1,000 keys");
        }

        var read = await BeginRead(cancellationToken).ConfigureAwait(false);
        if (read.IsError || read.Value is not { } session)
        {
            return read.IsError ? read.Error : Results.Success<IReadOnlyList<RecordKey>>([]);
        }

        await using (session.ConfigureAwait(false))
        {
            var statement = new SqlStatement(RecordSql.DueForReread, c => c
                .Bind("@source", source.Value).Bind("@kind", RecordWire.Of(RecordKind.Pr)).Bind("@state", RecordWire.Of(RecordState.Open))
                .Bind("@staleBefore", staleBefore).Bind("@limit", limit));
            var rows = await SqliteQueries.List(session, statement, RecordMappers.Key, cancellationToken).ConfigureAwait(false);
            return rows.IsError ? ContextDatabase.Translate(rows.Error) : rows;
        }
    }
}
