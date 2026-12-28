namespace Aw.Sindri.Infrastructure.Ledger;

/// <summary>Who says they checked the conversation, and the transport drain for the locked attempt.</summary>
internal sealed record ReplyInspection(string By, bool Inspected, Func<string, long, CancellationToken, ValueTask<bool>> SealAndDrain);
