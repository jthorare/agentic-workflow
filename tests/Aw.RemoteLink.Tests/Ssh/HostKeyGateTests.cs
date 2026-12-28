using Aw.RemoteLink.Infrastructure.Ssh;
using Renci.SshNet.Common;
using Renci.SshNet.Security;

namespace Aw.RemoteLink.Tests.Ssh;

/// <summary>A session asks about its host key once, and holds on to the answer for that key only.</summary>
public sealed class HostKeyGateTests
{
    [Fact, Trait("Lane", "unit")]
    public void Another_key_later_in_the_session_is_refused_without_asking()
    {
        var asked = 0;
        var gate = new HostKeyGate(_ => ++asked > 0);

        Assert.True(Shown(gate, 1).CanTrust);
        Assert.True(Shown(gate, 1).CanTrust);
        var other = Shown(gate, 2);

        Assert.False(other.CanTrust);
        Assert.Equal(other.FingerPrintSHA256, gate.Refused?.Sha256);
        Assert.Equal(1, asked);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_key_that_was_refused_stays_refused_without_asking_again()
    {
        var asked = 0;
        var gate = new HostKeyGate(_ => ++asked < 0);

        Assert.False(Shown(gate, 1).CanTrust);
        Assert.False(Shown(gate, 1).CanTrust);
        Assert.Equal(1, asked);
    }

    private static HostKeyEventArgs Shown(HostKeyGate gate, byte seed)
    {
        var bytes = new byte[32];
        Array.Fill(bytes, seed);
        using var key = new ED25519Key(bytes);
        var shown = new HostKeyEventArgs(new KeyHostAlgorithm("ssh-ed25519", key));
        gate.Answer(sender: null, shown);
        return shown;
    }
}
