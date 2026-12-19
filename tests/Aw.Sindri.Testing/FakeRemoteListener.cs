using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Remote;

namespace Aw.Sindri.Testing;

/// <summary>A remote port that only remembers whether it is open; set <see cref="FailsToOpen"/> to make the next open answer SND-REMOTE-004.</summary>
public sealed class FakeRemoteListener : IRemoteListener
{
    /// <inheritdoc/>
    public int Port { get; init; } = RemotePorts.Default;

    /// <inheritdoc/>
    public bool Listening { get; private set; }

    /// <inheritdoc/>
    public string SshTarget { get; init; } = "owner@host";

    /// <summary>Gets or sets why the port can't open, or null when it can.</summary>
    public string? FailsToOpen { get; set; }

    /// <inheritdoc/>
    public ValueTask<Result<Unit>> Open(CancellationToken cancellationToken)
    {
        if (FailsToOpen is { } why)
        {
            return ValueTask.FromResult<Result<Unit>>(SindriErrors.RemoteOff.With(why));
        }

        Listening = true;
        return ValueTask.FromResult<Result<Unit>>(Unit.Value);
    }

    /// <inheritdoc/>
    public ValueTask<Result<Unit>> Close(CancellationToken cancellationToken)
    {
        Listening = false;
        return ValueTask.FromResult<Result<Unit>>(Unit.Value);
    }
}
