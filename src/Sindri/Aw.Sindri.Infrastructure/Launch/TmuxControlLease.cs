using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>One viewer's share of its session's control client.</summary>
internal sealed class TmuxControlLease(TmuxControlHub hub, TerminalTarget target, Action wake) : IDisposable
{
    private TaskCompletionSource? _next;

    public (string Socket, bool IsPath, string Session) Key => (target.Socket, target.SocketIsPath, target.Session);

    /// <summary>Gets or sets the id tmux names the watched pane by in its output lines.</summary>
    public string? PaneId { get; set; }

    /// <summary>Gets whether tmux took the attach.</summary>
    public Task<bool> Ready => hub.Current(target)?.Attached ?? Task.FromResult(false);

    /// <summary>Gets the client once it is attached and while it lives; null means: spawn tmux.</summary>
    public TmuxControlClient? Client => hub.Current(target)?.Client is { Closed: false, Ready: { IsCompletedSuccessfully: true, Result: true } } client ? client : null;

    public Task NextOutput() => (_next ??= new(TaskCreationOptions.RunContinuationsAsynchronously)).Task;

    public void Wake()
    {
        _ = Interlocked.Exchange(ref _next, null)?.TrySetResult();
        wake();
    }

    public void Dispose() => hub.Leave(this);
}
