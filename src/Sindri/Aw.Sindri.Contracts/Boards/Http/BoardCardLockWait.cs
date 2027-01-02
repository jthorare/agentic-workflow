namespace Aw.Sindri.Contracts.Boards.Http;

/// <summary>The lock a card's running test is queued for. It is neither a pass nor a failure.</summary>
/// <param name="Lock">'qa-stack' or 'heavy-job'.</param>
/// <param name="Since">When the run joined the queue.</param>
public sealed record BoardCardLockWait(string Lock, DateTimeOffset Since);
