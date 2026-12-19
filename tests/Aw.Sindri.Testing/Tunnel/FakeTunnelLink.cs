using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Tunnel;

namespace Aw.Sindri.Testing.Tunnel;

/// <summary>The host's remote listener as a script. It knows one device token; any other is refused the way a revoked one is.</summary>
public sealed class FakeTunnelLink : ITunnelLink
{
    /// <summary>The token a pairing hands out.</summary>
    public const string Minted = "token-minted-by-the-host";

    /// <summary>The install id the host names over ssh and through the tunnel.</summary>
    public const string Install = "0123456789abcdef0123456789abcdef";

    /// <summary>Gets or sets the install id of what answers on the local port.</summary>
    public string Answering { get; set; } = Install;

    /// <summary>Gets or sets a value indicating whether the forward answers HTTP.</summary>
    public bool Up { get; set; } = true;

    /// <summary>Gets or sets who the host says it is.</summary>
    public Ping Host { get; set; } = new(Pid: 900, Epoch: 3);

    /// <summary>Gets or sets a value indicating whether the host refuses every token (the device was revoked).</summary>
    public bool Revoked { get; set; }

    /// <summary>Gets or sets what the pair exchange ends with, or null to pair.</summary>
    public Error? PairError { get; set; }

    /// <summary>Gets the codes exchanged, oldest first.</summary>
    public List<string> Codes { get; } = [];

    /// <summary>Gets the device names paired as, oldest first.</summary>
    public List<string> Names { get; } = [];

    /// <summary>Gets how many probes were made as a device.</summary>
    public int Checks { get; private set; }

    /// <summary>Gets how many times the local port was asked who answers.</summary>
    public int Reaches { get; private set; }

    /// <inheritdoc />
    public ValueTask<string?> Reached(int localPort, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Reaches++;
        return ValueTask.FromResult(Up ? Answering : null);
    }

    /// <inheritdoc />
    public ValueTask<Result<PairedLink>> Pair(int localPort, PairCode code, string deviceName, CancellationToken cancellationToken)
    {
        Codes.Add(code.Value);
        Names.Add(deviceName);
        return ValueTask.FromResult<Result<PairedLink>>(PairError is { } error ? error : new PairedLink("dev_1", new DeviceToken(Minted)));
    }

    /// <inheritdoc />
    public ValueTask<Result<Ping>> Check(int localPort, DeviceToken token, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Checks++;
        if (!Up)
        {
            return ValueTask.FromResult<Result<Ping>>(SindriErrors.TunnelFailed.With("nothing answered through the tunnel"));
        }

        return ValueTask.FromResult<Result<Ping>>(Revoked || token.Value != Minted ? SindriErrors.DeviceRevoked.With("the host refuses this machine's device token") : Host);
    }
}
