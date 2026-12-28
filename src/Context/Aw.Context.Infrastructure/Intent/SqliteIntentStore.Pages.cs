using System.Text;
using Aw.Context.Core.Linking;
using Aw.Kernel.Data;
using Aw.Kernel.Json;

namespace Aw.Context.Infrastructure.Intent;

/// <summary>A page's writes: only what differs from the stored rows, so stamp_intent stays when nothing the layer reads changed (issue 5852).</summary>
internal sealed partial class SqliteIntentStore
{
    private static IEnumerable<SqlStatement> Statements(IntentPage page)
    {
        var links = page.Links.DistinctBy(l => (l.Record, l.Target, l.Rule)).ToList();   // the first of a duplicate wins
        var keys = links.ToLookup(l => l.Record, l => IntentMappers.Of(l.Rule) + " " + l.Target.Value);
        foreach (var record in page.Records)
        {
            yield return new SqlStatement(IntentSql.UpsertRecord, c => c.Bind("@key", record.Key.Value).Bind("@source", record.Source.Value).Bind("@version", record.Version)
                .Bind("@title", record.Title).Bind("@aliases", IntentMappers.Joined(record.Aliases)).Bind("@at", page.At).BindCreated(record.CreatedAt));
            var kept = Encoding.UTF8.GetString(AwJson.Serialize(keys[record.Key].ToArray(), _keysJson));
            yield return new SqlStatement(IntentSql.DeleteGoneLinks, c => c.Bind("@record", record.Key.Value).Bind("@keys", kept));
            if (page.MapVersion > 0)
            {
                yield return new SqlStatement(IntentSql.MarkLinked, c => c.Bind("@record", record.Key.Value).Bind("@map", page.MapVersion));
            }
        }

        foreach (var link in links)
        {
            yield return new SqlStatement(IntentSql.InsertLink, c => c.Bind("@record", link.Record.Value).Bind("@target", link.Target.Value).Bind("@rule", IntentMappers.Of(link.Rule))
                .Bind("@confidence", link.Confidence).Bind("@span", link.SpanHash).Bind("@at", page.At));
        }

        yield return new SqlStatement(IntentSql.Synced, c => c.Bind("@source", page.Source.Value).Bind("@cursor", page.Cursor).Bind("@at", page.At));
    }
}
