using System.Diagnostics;
using System.Globalization;
using Aw.RemoteLink.Core;
using Aw.RemoteLink.Infrastructure.OpenSsh;

namespace Aw.RemoteLink.Tests.Ssh;

/// <summary>
/// A person's ssh setup of the test's own: a config file, a known_hosts file and a throwaway key, in one temp folder. The config names no other file and no agent, so the ssh
/// program reads nothing of the real home.
/// </summary>
internal sealed class OwnSsh : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("aw-own-ssh-");
    private readonly ScratchSshd _server;

    internal OwnSsh(ScratchSshd server)
    {
        _server = server;
        Make("id");
        Make("stranger");
        File.AppendAllText(server.AuthorizedKeys, File.ReadAllText(At("id.pub")));
        Know(File.ReadAllText(server.HostKey + ".pub"));
        Use("id");
    }

    internal SshEndpoint Endpoint => new("127.0.0.1", _server.Port, Environment.UserName);

    internal OpenSshTransport Transport => new(At("config"), TimeProvider.System);

    /// <summary>Makes ssh offer this key, and adds more config lines.</summary>
    internal void Use(string key, params string[] more) => File.WriteAllLines(At("config"),
    [
        .. more, "IdentityFile " + At(key), "IdentitiesOnly yes", "IdentityAgent none", "GlobalKnownHostsFile none", "UserKnownHostsFile " + At("known_hosts"),
    ]);

    /// <summary>Sets the one host key this person knows for the server, or none.</summary>
    internal void Know(string? publicKey) => File.WriteAllText(At("known_hosts"), publicKey is null ? string.Empty
        : string.Create(CultureInfo.InvariantCulture, $"[127.0.0.1]:{_server.Port} {publicKey}"));

    internal string PublicKey(string name) => File.ReadAllText(At(name + ".pub"));

    public void Dispose() => _root.Delete(recursive: true);

    private string At(string name) => Path.Combine(_root.FullName, name);

    private void Make(string name)
    {
        using var made = Process.Start(new ProcessStartInfo("ssh-keygen", ["-q", "-t", "ed25519", "-N", string.Empty, "-C", "scratch", "-f", At(name)]))!;
        made.WaitForExit();
        Assert.Equal(0, made.ExitCode);
    }
}
