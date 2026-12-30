using Aw.RemoteLink.Core;
using Aw.RemoteLink.Infrastructure.Ssh;
using Renci.SshNet.Common;

namespace Aw.RemoteLink.Tests.Ssh;

/// <summary>Which reason the link hears for what SSH.NET threw.</summary>
public sealed class OpenFailuresTests
{
    // why: a server with a low MaxAuthTries answers a refused key with a goodbye, and a link that keeps trying must end on it
    [Theory, Trait("Lane", "unit")]
    [InlineData("The connection was closed by the server: Too many authentication failures (ProtocolError).", SshOpenFailureKind.KeyRejected)]
    [InlineData("The connection was closed by the server: bye (ByApplication).", SshOpenFailureKind.Other)]
    public void A_goodbye_for_too_many_tries_is_a_refused_key(string said, SshOpenFailureKind kind)
    {
        using var key = new EnclaveKey();
        using var methods = new SignInMethods("joi", SshSignIn.WithKey(key));

        var failure = OpenFailures.From(new SshConnectionException(said), new HostKeyGate(static _ => true), methods);

        Assert.Equal((kind, said), (failure.Kind, failure.Text));
    }
}
