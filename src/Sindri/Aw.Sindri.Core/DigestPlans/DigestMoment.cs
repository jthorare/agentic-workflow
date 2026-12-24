namespace Aw.Sindri.Core.DigestPlans;

/// <summary>The due time a digest is made for (issue 5255).</summary>
/// <param name="Due">The due time.</param>
/// <param name="Now">The time now.</param>
/// <param name="Cursor">The last ledger sequence the digest covers.</param>
/// <param name="Timezone">The timezone the due time was read in.</param>
public sealed record DigestMoment(DateTimeOffset Due, DateTimeOffset Now, long Cursor, string Timezone);
