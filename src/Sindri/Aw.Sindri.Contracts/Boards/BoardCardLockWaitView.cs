namespace Aw.Sindri.Contracts.Boards;

/// <summary>The lock a card's running test is queued for.</summary>
/// <param name="Lock">'qa-stack' or 'heavy-job'.</param>
/// <param name="Since">When the run joined the queue.</param>
public sealed record BoardCardLockWaitView(string Lock, DateTimeOffset Since);
