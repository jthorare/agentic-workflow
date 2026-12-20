using Aw.Sindri.Core.Tunnel;

namespace Aw.Sindri.Tests.Tunnel;

/// <summary>What 'ssh -G' says a host resolves to.</summary>
public sealed class SshResolvedTests
{
    private const string Dump = "user joi\nhostname box.example\nport 2222\naddressfamily any\nbatchmode no\nidentityfile ~/.ssh/id_ed25519\nforwardagent no\n";

    [Fact, Trait("Lane", "unit")]
    public void A_realistic_dump_gives_the_host_name_user_and_port()
    {
        Assert.Equal(new SshResolved("box.example", "joi", 2222), SshResolved.Parse(Dump));
    }

    [Fact, Trait("Lane", "unit")]
    public void A_dump_without_a_port_line_means_port_22()
    {
        Assert.Equal(22, SshResolved.Parse("hostname box\nuser joi\n")?.Port);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_dump_without_a_hostname_is_null()
    {
        Assert.Null(SshResolved.Parse("user joi\nport 22\n"));
        Assert.Null(SshResolved.Parse(string.Empty));
    }
}
