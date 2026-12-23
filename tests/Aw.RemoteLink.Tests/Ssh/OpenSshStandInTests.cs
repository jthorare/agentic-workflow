using Aw.Kernel.Testing;
using Aw.RemoteLink.Core;
using Aw.RemoteLink.Infrastructure.OpenSsh;

namespace Aw.RemoteLink.Tests.Ssh;

/// <summary>What the link does with an ssh program that can't hand over the host key. The program is a shell script of the test's own.</summary>
[Lane(TestLane.Unit)]
public sealed class OpenSshStandInTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("aw-standin-");

    public void Dispose() => _root.Delete(recursive: true);

    [Theory]
    [InlineData("knownhostscommand")]
    [InlineData("forkafterauthentication")]
    public async Task An_ssh_that_is_too_old_is_refused_with_the_version_it_needs_and_the_one_there_is(string option)
    {
        var opened = await Open(string.Join('\n',
            """if [ "$1" = -V ]; then echo 'OpenSSH_8.4p1, OpenSSL 1.1.1' >&2; exit 0; fi""",
            $"echo 'command-line: line 0: Bad configuration option: {option}' >&2",
            """exit 255"""));

        Assert.Null(opened.Session);
        Assert.Contains("needs OpenSSH 8.7 or later", opened.Failure?.Text, StringComparison.Ordinal);
        Assert.Contains("OpenSSH_8.4p1", opened.Failure?.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_ssh_that_signs_in_and_hands_over_no_key_gets_no_session()
    {
        // It makes the control socket's path, so the connect counts as signed in, and waits for its input to close. It prints a key line on the way.
        var opened = await Open(string.Join('\n',
            """for a in "$@"; do case "$a" in ControlPath=*) : > "${a#ControlPath=}" ;; -O) exit 0 ;; esac; done""",
            """echo 'debug1: Server host key: ssh-ed25519 SHA256:rU0I5W4cAa4HVqLWj78E5pcFXv6Bwo5LJ2Pw8RKGbjA' >&2""",
            """exec cat >/dev/null"""));

        Assert.Null(opened.Session);
        Assert.Contains("handed over no host key", opened.Failure?.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_config_that_asks_for_md5_fingerprints_still_gives_a_session()
    {
        // It writes the key the way a config with 'FingerprintHash md5' would, unless the command line asks for SHA256.
        await using var session = (await Open(string.Join('\n',
            """hash='MD5:16:27:ac:a5:76:28:2d:36:63:1b:56:4d:eb:df:a6:48'""",
            """for a in "$@"; do""",
            """  case "$a" in""",
            """    -O) exit 0 ;;""",
            """    FingerprintHash=sha256) hash='SHA256:rU0I5W4cAa4HVqLWj78E5pcFXv6Bwo5LJ2Pw8RKGbjA' ;;""",
            """    ControlPath=*) socket="${a#ControlPath=}" ;;""",
            """    KnownHostsCommand=*) key="${a##* \"}"; key="${key%\"}" ;;""",
            """  esac""",
            """done""",
            "echo \"ssh-ed25519 $hash\" > \"$key\"",
            ": > \"$socket\"",
            """exec cat >/dev/null"""))).Session;

        Assert.NotNull(session);
    }

    private async Task<SshOpenResult> Open(string body)
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "needs a shell");
        var program = Path.Combine(_root.FullName, "ssh");
        _ = ExecutableScript.Write(program, body + "\n");
        using var key = new EnclaveKey();
        var transport = new OpenSshTransport(configFile: null, TimeProvider.System, program);
        return await transport.Open(new SshEndpoint("desk", 22, "me"), SshSignIn.WithKey(key), static _ => true, TestContext.Current.CancellationToken);
    }
}
