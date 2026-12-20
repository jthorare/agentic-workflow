namespace Aw.Sindri.Core.Tunnel;

/// <summary>One running 'ssh -N -L'. Disposing it ends that ssh, and only that one, and waits until it is gone.</summary>
public interface ITunnelProcess : IAsyncDisposable
{
    /// <summary>Gets the ssh process as recorded.</summary>
    public ProcessMark Mark { get; }

    /// <summary>Gets a task that ends when ssh exits.</summary>
    public Task Exited { get; }

    /// <summary>What ssh wrote to stderr so far (its last 2 KB): its own reason when it exits.</summary>
    /// <returns>The text.</returns>
    public string Said();
}
