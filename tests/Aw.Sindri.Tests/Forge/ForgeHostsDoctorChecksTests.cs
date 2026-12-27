using Aw.Kernel.Testing;
using Aw.Sindri.Core.Doctor;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Host.Forge;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Forge;

[Lane(TestLane.Unit)]
public sealed class ForgeHostsDoctorChecksTests
{
    [Fact]
    public async Task A_repo_host_missing_from_the_list_is_named_with_its_repo_and_the_setting()
    {
        var check = Assert.Single(await Run(new ForgeSettings(Adapter: "file", Hosts: ["other.test"])));

        Assert.Equal(("forge:hosts", CheckState.Warn), (check.Name, check.State));
        Assert.Equal("workflow.forge.hosts does not list the host of widgets (forge.test), so Sindri reads no pull requests there", check.Detail);
        Assert.Equal("add forge.test to workflow.forge.hosts in profile.yaml", check.Fix);
    }

    [Theory]
    [InlineData("forge.test")]
    [InlineData("Forge.Test")]
    public async Task A_listed_host_leaves_no_row(string listed) =>
        Assert.Empty(await Run(new ForgeSettings(Adapter: "file", Hosts: ["other.test", listed])));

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
    public async Task A_profile_with_no_adapter_has_no_list_to_fix() => Assert.Empty(await Run(forge: null));

    // the profile's second repo, 'local', has no origin and stays quiet in every case
    private static async Task<IReadOnlyList<DoctorCheck>> Run(ForgeSettings? forge)
    {
        var profiles = new InMemoryProfiles();
        var profile = new SindriProfile(1, "thor", Repos: [new RepoEntry("widgets", "/work/widgets"), new RepoEntry("local", "/work/local")],
            Workflow: forge is null ? null : new WorkflowSettings(Forge: forge));
        _ = await profiles.Save(new LoadedProfile(profile, ProfileHash.From(new string('b', 64)), "/home/profile.yaml"), TestContext.Current.CancellationToken);
        return await new ForgeHostsDoctorChecks(profiles, new Origins()).Run(TestContext.Current.CancellationToken);
    }

    private sealed class Origins : IRepoOrigins
    {
        public PullRepo? Of(string path) => path == "/work/widgets" ? new PullRepo("forge.test", "acme", "widgets") : null;
    }
}
