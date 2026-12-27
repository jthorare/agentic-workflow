using Aw.Kernel.Testing;
using Aw.Sindri.Core.Doctor;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Host.Forge;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Connections;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Forge;

[Lane(TestLane.Unit)]
public sealed class ForgeHostsDoctorChecksTests
{
    [Fact]
    public async Task A_repo_host_missing_from_the_list_is_named_with_its_repo_and_the_setting()
    {
        var check = Assert.Single(await Run(new ForgeSettings(Adapter: "file", Hosts: ["other.test"])));

        Assert.Equal(("forge:hosts", CheckState.Warn), (check.Name, check.State));
        Assert.Equal("workflow.forge.hosts does not list the host of widgets (forge.test), so Sindri does not look for pull requests from branches there", check.Detail);
        Assert.Equal("add forge.test to workflow.forge.hosts in profile.yaml", check.Fix);
    }

    [Theory]
    [InlineData("forge.test")]
    [InlineData("Forge.Test")]
    public async Task A_listed_host_leaves_no_row(string listed) =>
        Assert.Empty(await Run(new ForgeSettings(Adapter: "file", Hosts: ["other.test", listed])));

    [Fact]
    public void Githubs_ssh_door_is_not_offered_as_a_host_to_list() =>
        Assert.Equal(
            "'ssh.github.com' is an ssh name, not a server: set the repo's origin to the server's own address, such as github.com",
            ForgeSkips.Words(new ForgeSettings(Adapter: "file"), [("widgets", "ssh.github.com")]).Fix);

    [Fact]
    public void A_server_with_no_dot_in_its_name_is_listed_and_the_ssh_case_is_only_an_if() =>
        Assert.Equal(
            "add gitserver to workflow.forge.hosts in profile.yaml; if gitserver is a name from your ssh config, set the repo's origin to the server's own address instead",
            ForgeSkips.Words(new ForgeSettings(Adapter: "file"), [("widgets", "gitserver")]).Fix);

    [Fact]
    public void Every_skipped_host_gets_its_advice() =>
        Assert.Equal(
            "add forge.example to workflow.forge.hosts in profile.yaml; 'ssh.github.com' is an ssh name, not a server: set the repo's origin to the server's own address, such as github.com",
            ForgeSkips.Words(new ForgeSettings(Adapter: "file"), [("widgets", "ssh.github.com"), ("gadgets", "forge.example")]).Fix);

    [Fact]
    public async Task An_adapter_with_no_hosts_names_the_host_to_add()
    {
        var check = Assert.Single(await Run(new ForgeSettings(Adapter: "github")));

        Assert.Equal("add forge.test to workflow.forge.hosts in profile.yaml", check.Fix);
    }

    [Fact]
    public async Task The_github_adapter_takes_one_host_so_the_fix_never_says_to_add_a_second()
    {
        var check = Assert.Single(await Run(new ForgeSettings(Adapter: "github", Hosts: ["github.com"])));

        Assert.Contains("widgets (forge.test)", check.Detail, StringComparison.Ordinal);
        Assert.Equal("the github adapter takes one host: set workflow.forge.hosts in profile.yaml to the host of the repos Sindri should read", check.Fix);
    }

    [Fact]
    public async Task A_profile_with_no_adapter_and_no_connection_has_no_forge() => Assert.Empty(await Run(forge: null));

    [Fact]
    public async Task A_connected_github_with_no_adapter_names_the_repo_the_host_and_what_to_set()
    {
        var check = Assert.Single(await Run(forge: null, connected: true));

        Assert.Equal("The connected GitHub reads github.com only, so Sindri does not look for pull requests from the branches of widgets (forge.test)", check.Detail);
        Assert.Equal("for a GitHub server, set workflow.forge.adapter to github and workflow.forge.hosts to forge.test in profile.yaml", check.Fix);
    }

    // the profile's second repo, 'local', has no origin and stays quiet in every case
    private static async Task<IReadOnlyList<DoctorCheck>> Run(ForgeSettings? forge, bool connected = false)
    {
        var profiles = new InMemoryProfiles();
        var profile = new SindriProfile(1, "thor", Repos: [new RepoEntry("widgets", "/work/widgets"), new RepoEntry("local", "/work/local")],
            Workflow: forge is null ? null : new WorkflowSettings(Forge: forge));
        _ = await profiles.Save(new LoadedProfile(profile, ProfileHash.From(new string('b', 64)), "/home/profile.yaml"), TestContext.Current.CancellationToken);
        var connections = new InMemoryConnectionStore();
        if (connected)
        {
            _ = (await connections.Insert(ConnectionSamples.Oauth(ConnectionSamples.Name("github", "work")), TestContext.Current.CancellationToken)).Value;
        }

        var forges = new EffectiveForge(profiles, connections, new FakeTimeProvider());
        return await new ForgeHostsDoctorChecks(profiles, forges, new Origins()).Run(TestContext.Current.CancellationToken);
    }

    private sealed class Origins : IRepoOrigins
    {
        public PullRepo? Of(string path) => path == "/work/widgets" ? new PullRepo("forge.test", "acme", "widgets") : null;
    }
}
