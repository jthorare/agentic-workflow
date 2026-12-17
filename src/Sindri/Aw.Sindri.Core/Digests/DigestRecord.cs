using System.Globalization;
using System.Text.Json.Serialization;

namespace Aw.Sindri.Core.Digests;

/// <summary>
/// The payload of 'digest.delivered' and 'digest.marked' (issue 5255): how one due time ended and where the next digest starts. Appending it is the delivery, so a digest is either recorded and
/// readable or not delivered at all. The first record is a mark made when the digest is first seen turned on.
/// </summary>
/// <param name="Due">The due time it settles; both events share one key per due time.</param>
/// <param name="At">When it was recorded.</param>
/// <param name="Since">The start of what the digest covers: the delivery before it, or when the digest was turned on.</param>
/// <param name="Cursor">The last ledger sequence it covers.</param>
/// <param name="Timezone">The timezone the due time was read in.</param>
/// <param name="Failing">What was failing at <paramref name="Cursor"/> ('service:&lt;name&gt;', 'workflow:&lt;slug&gt;'); only what a later success can end, so no single run.</param>
/// <param name="Recovered">What failed before and works again, so its old rows are not listed as failures.</param>
/// <param name="Known">The marks of every open decision and failure, so the next digest knows which are new.</param>
/// <param name="Digest">What was delivered; null (left out) on a mark.</param>
public sealed record DigestRecord(
    DateTimeOffset Due,
    DateTimeOffset At,
    DateTimeOffset Since,
    long Cursor,
    string Timezone,
    IReadOnlyList<string> Failing,
    IReadOnlyList<string> Recovered,
    IReadOnlyList<string> Known,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DailyDigest? Digest = null)
{
    /// <summary>The start of both events' idempotency key.</summary>
    public const string KeyPrefix = "digest:";

    /// <summary>The record's idempotency key: one per due time, and in time order as text, so the greatest key is the newest record.</summary>
    /// <returns>'digest:' and the due time in UTC.</returns>
    public string Key() => KeyPrefix + Due.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'", CultureInfo.InvariantCulture);
}
