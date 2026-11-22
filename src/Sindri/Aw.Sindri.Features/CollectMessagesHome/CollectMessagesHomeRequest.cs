using Aw.Sindri.Core.Lease;

namespace Aw.Sindri.Features.CollectMessagesHome;

/// <summary>One pass of the Messages Home collector (messages spec §9.2, M1i): raise and clear the `dm` and `mention` rows the Needs reply list holds now.</summary>
/// <param name="Grant">The lease the pass appends the home.row.* events under.</param>
/// <param name="Now">When the pass runs: the rows' source read time.</param>
internal sealed record CollectMessagesHomeRequest(LeaseGrant Grant, DateTimeOffset Now);
