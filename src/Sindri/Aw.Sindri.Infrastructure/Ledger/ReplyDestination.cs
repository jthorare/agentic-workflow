namespace Aw.Sindri.Infrastructure.Ledger;

/// <summary>Server resolution under the card gate, independent of the client preconditions.</summary>
internal sealed record ReplyDestination(string Canonical, string Fingerprint, long ResolvedThrough);
