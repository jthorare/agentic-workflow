namespace Aw.Sindri.Core.Launches;

/// <summary>A launch's test run queued for a lock, as its wait file says.</summary>
/// <param name="Lock">'qa-stack' or 'heavy-job'.</param>
/// <param name="Since">When the run joined the queue.</param>
/// <param name="Beat">When the waiter last rewrote the file.</param>
public sealed record LaunchLockWait(string Lock, DateTimeOffset Since, DateTimeOffset Beat);
