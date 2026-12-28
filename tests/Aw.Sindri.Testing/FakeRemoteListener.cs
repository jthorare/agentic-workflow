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

    public string? ClosedReason { get; private set; }

    /// <summary>Gets or sets a value indicating whether the port is still on its way, as it is until the first open or close ends.</summary>
    public bool Opening { get; set; } = true;

    /// <inheritdoc/>
    public ValueTask<Result<Unit>> Open(CancellationToken cancellationToken)
    {
        Opening = false;
        if (FailsToOpen is { } why)
        {
            ClosedReason = why;
            return ValueTask.FromResult<Result<Unit>>(SindriErrors.RemoteOff.With(why));
        }

        ClosedReason = null;

        Listening = true;
        return ValueTask.FromResult<Result<Unit>>(Unit.Value);
    }

    /// <inheritdoc/>
    public ValueTask<Result<Unit>> Close(CancellationToken cancellationToken)
    {
        (Listening, ClosedReason, Opening) = (false, null, false);
        return ValueTask.FromResult<Result<Unit>>(Unit.Value);
    }
}
