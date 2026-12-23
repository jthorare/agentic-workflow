using Aw.Sindri.Core.Tunnel;

namespace Aw.Sindri.Testing.Tunnel;

/// <summary>The recorded processes as a set of live marks. Stopping one removes it and is recorded.</summary>
public sealed class FakeTunnelProcesses : ITunnelProcesses
{
    /// <summary>Gets this process.</summary>
    public ProcessMark Me { get; } = new(100, KnownMark.Started);

    /// <summary>Gets the processes that run.</summary>
    public ISet<ProcessMark> Running { get; } = new HashSet<ProcessMark>();

    /// <summary>Gets the processes asked to end, oldest first.</summary>
    public IList<ProcessMark> Stopped { get; } = [];

    /// <summary>Gets or sets what runs when a process is asked to end (a test releases that keeper's lock here).</summary>
    public Action<ProcessMark>? OnStop { get; set; }

    /// <inheritdoc />
    public ProcessMark Self() => Me;

    /// <inheritdoc />
    public bool Alive(ProcessMark mark) => Running.Contains(mark);

    /// <inheritdoc />
    public bool Stop(ProcessMark mark)
    {
        if (!Running.Remove(mark))
        {
            return false;
        }

        Stopped.Add(mark);
        OnStop?.Invoke(mark);
        return true;
    }
}
