using Aw.Sindri.Core.Tunnel;

namespace Aw.Sindri.Testing.Tunnel;

/// <summary>An 'ssh -N -L' that never ran: the test ends it with <see cref="Exit"/>, and sees whether the code under test disposed it.</summary>
public sealed class FakeTunnelProcess(ProcessMark mark) : ITunnelProcess
{
    private readonly TaskCompletionSource _exited = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private string _said = string.Empty;

    /// <inheritdoc />
    public ProcessMark Mark { get; } = mark;

    /// <inheritdoc />
    public Task Exited => _exited.Task;

    /// <summary>Gets a value indicating whether the code under test ended this ssh.</summary>
    public bool Disposed { get; private set; }

    /// <summary>ssh exits by itself, having written <paramref name="stderr"/>.</summary>
    /// <param name="stderr">ssh's own reason.</param>
    public void Exit(string stderr = "")
    {
        _said = stderr;
        _ = _exited.TrySetResult();
    }

    /// <summary>ssh writes <paramref name="stderr"/> and keeps running.</summary>
    /// <param name="stderr">What ssh wrote.</param>
    public void Say(string stderr) => _said = stderr;

    /// <inheritdoc />
    public string Said() => _said;

    /// <inheritdoc />
    public ValueTask DisposeAsync()
    {
        Disposed = true;
        _ = _exited.TrySetResult();
        return ValueTask.CompletedTask;
    }
}
