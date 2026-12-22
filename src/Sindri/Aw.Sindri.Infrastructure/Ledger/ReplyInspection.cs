namespace Aw.Sindri.Infrastructure.Ledger;

/// <summary>Owner attestation and transport drain for the locked attempt.</summary>
internal sealed record ReplyInspection(bool Human, bool Inspected, Func<string, long, CancellationToken, ValueTask<bool>> SealAndDrain);
