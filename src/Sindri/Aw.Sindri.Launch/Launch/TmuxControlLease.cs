using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>One viewer's share of its session's control client.</summary>
internal sealed class TmuxControlLease : IDisposable
{
    private readonly TmuxControlHub _hub;
    private readonly TerminalTarget _target;
    private readonly Action _wake;
    private TaskCompletionSource? _next;

    public TmuxControlLease(TmuxControlHub hub, TerminalTarget target, Action wake)
    {
        (_hub, _target, _wake) = (hub, target, wake);
        Key = (target.Socket, target.SocketIsPath, target.Session);
    }

    public (string Socket, bool IsPath, string Session) Key { get; }

    /// <summary>Gets or sets the id tmux names the watched pane by in its output lines.</summary>
    public string? PaneId { get; set; }

    /// <summary>Gets whether tmux took the attach.</summary>
    public Task<bool> Ready => _hub.Current(_target)?.Attached ?? Task.FromResult(false);

    /// <summary>Gets the client once it is attached and while it lives; null means: spawn tmux.</summary>
    public TmuxControlHub.Attachment? Attached => _hub.Current(_target) is { Up: true, Client.Closed: false } live ? live : null;

    public Task NextOutput() => (_next ??= new(TaskCreationOptions.RunContinuationsAsynchronously)).Task;

    public void Wake()
    {
        _ = Interlocked.Exchange(ref _next, value: null)?.TrySetResult();
        _wake();
    }

    public void Dispose() => _hub.Leave(this);
}
