namespace Aw.Sindri.Ui.Api.Boards;

/// <summary>The lock a card's running test is queued for.</summary>
/// <param name="Lock">'qa-stack' or 'heavy-job'.</param>
/// <param name="Since">When the run joined the queue.</param>
internal sealed record BoardCardLockWaitView(string Lock, DateTimeOffset Since);
