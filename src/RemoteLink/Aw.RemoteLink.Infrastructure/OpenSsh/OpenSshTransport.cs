using Aw.RemoteLink.Core;

namespace Aw.RemoteLink.Infrastructure.OpenSsh;

/// <summary>
/// The link over this computer's own ssh program, so the person's config, agent, jump hosts and security keys work as in a terminal. ssh checks the host key against
/// the person's known_hosts before it signs in, and the link's own pin is checked after that. So a key that only the link trusts never gets a sign-in, and the sign-in
/// comes before the link's trust answer. The link's signer is not used: the keys are ssh's. Linux and macOS only, because ssh on Windows has no control socket.
/// </summary>
/// <param name="configFile">An ssh config file to read instead of the person's own, or null for theirs. Every test names one.</param>
/// <param name="clock">The clock of the waits.</param>
/// <param name="program">The ssh program. A test names a stand-in.</param>
internal sealed class OpenSshTransport(string? configFile, TimeProvider clock, string program = "ssh") : ISshTransport
{
    public async ValueTask<SshOpenResult> Open(SshEndpoint endpoint, SshSignIn signIn, Func<HostKeyOffer, bool> trust, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(endpoint);
        ArgumentNullException.ThrowIfNull(signIn);
        ArgumentNullException.ThrowIfNull(trust);
        cancellationToken.ThrowIfCancellationRequested();
        if (Refusal(endpoint, signIn) is { } refusal)
        {
            return Failed(refusal);
        }

        var (master, why) = SshMaster.Start(endpoint, configFile, clock, program);
        if (master is null)
        {
            return Failed(why);
        }

        var handed = false;
        try
        {
            var result = await SignedIn(master, endpoint.Host, trust, cancellationToken).ConfigureAwait(false);
            handed = result.Session is not null;
            return result;
        }
        finally
        {
            if (!handed)
            {
                await master.DisposeAsync().ConfigureAwait(false);
            }
        }
    }

    private static string? Refusal(SshEndpoint endpoint, SshSignIn signIn)
    {
        if (OperatingSystem.IsWindows())
        {
            return "a link over the ssh program needs Linux or macOS";
        }

        if (signIn.Password is not null)
        {
            return "a link over the ssh program takes no password. Sign in with a key";
        }

        return SshArguments.Takes(endpoint) ? null : "ssh can't take this host or login name";
    }

    private async ValueTask<SshOpenResult> SignedIn(SshMaster master, string host, Func<HostKeyOffer, bool> trust, CancellationToken cancellationToken)
    {
        using var late = new CancellationTokenSource(OpenSshLimits.Connect, clock);
        using var ends = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, late.Token);
        try
        {
            if (!await master.Up(ends.Token).ConfigureAwait(false))
            {
                var failure = master.Failure(host);
                return SshTalk.TooOld(failure.Text ?? string.Empty)
                    ? Failed(await Outdated(ends.Token).ConfigureAwait(false))
                    : SshOpenResult.Refused(failure);
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return SshOpenResult.Refused(new SshOpenFailure(SshOpenFailureKind.TimedOut, "ssh didn't sign in within a minute"));
        }

        if (master.Offered is not { } offered)
        {
            return Failed("ssh signed in and handed over no host key, so there is nothing to compare and the connection is closed");
        }

        if (!trust(offered))
        {
            return SshOpenResult.Refused(new SshOpenFailure(SshOpenFailureKind.HostKeyRejected, "the host key is not trusted", offered));
        }

#pragma warning disable CA2000 // why: the caller owns the session and disposes it
        return SshOpenResult.Opened(new OpenSshSession(master, clock));
#pragma warning restore CA2000
    }

    // There is no other way to the key: ssh's output holds the server's own text.
    private async Task<string> Outdated(CancellationToken cancellationToken)
    {
        var (_, _, said) = await SshChild.Run(["-V"], cancellationToken, program).ConfigureAwait(false);
        return $"this computer's ssh is too old: it needs OpenSSH 8.7 or later, which hands over the host key, and this one is {LinkRules.Clean(said)}";
    }

    private static SshOpenResult Failed(string? why) => SshOpenResult.Refused(new SshOpenFailure(SshOpenFailureKind.Other, why));
}
