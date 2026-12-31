using Aw.Sindri.Contracts.Context.Http;

namespace Aw.Sindri.Contracts.Linear.Http;

/// <summary>200 of the edit route: the edit is in Linear.</summary>
/// <param name="Outcome">"applied".</param>
/// <param name="Warning">SND-LINEAR-013 when Linear took the edit but Sindri's store write failed; else the code of the ledger's error when Sindri couldn't record the edit's event (nothing to send again); else null.</param>
/// <param name="AlreadyApplied">True when every field was already at its new value, so nothing was sent; else null.</param>
/// <param name="Issue">The issue as the re-read serves it; when the store is behind Linear (SND-LINEAR-013, or nothing to send), with Linear's values laid over it.</param>
public sealed record LinearChangeApplied(string Outcome, string? Warning, bool? AlreadyApplied, GetLinearIssueResponse Issue);
