using Aw.Kernel.Testing;
using Aw.Sindri.Core.Connections;
using Aw.Sindri.Core.Doctor;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Host.Forge;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Forge;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Forge;

/// <summary>A connected GitHub account was made for github.com, so a forge on another host never gets its token.</summary>
public sealed class ForgeConnectionHostTests
{
    private readonly CountedCredentials _connected = new();

    [Fact, Trait("Lane", "unit")]
    public async Task The_forge_never_asks_for_the_connections_token_for_another_host()
    {
        await using var provider = await Registered("ghe.example.com", pulls: null);

        var self = await provider.GetRequiredService<IPullRequests>().Self(TestContext.Current.CancellationToken);

        Assert.True(self.IsError);
        Assert.Equal(0, _connected.Asked);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("ghe.example.com", CheckState.Fail, 0)]
    [InlineData("github.com", CheckState.Ok, 1)]
    [InlineData("GitHub.COM", CheckState.Ok, 1)]
    public async Task The_doctor_counts_the_connections_token_for_github_com_only(string host, CheckState state, int asked)
    {
        await using var provider = await Registered(host, new FakePullRequests(["github.com"]));
        await using var scope = provider.CreateAsyncScope();

        var check = Assert.Single(await scope.ServiceProvider.GetRequiredService<IDoctorChecks>().Run(TestContext.Current.CancellationToken));

        Assert.Equal(state, check.State);
        Assert.Equal(asked, _connected.Asked);
    }

    private async Task<ServiceProvider> Registered(string host, IPullRequests? pulls)
    {
        var profiles = new InMemoryProfiles();
        var profile = new SindriProfile(1, "thor", Workflow: new WorkflowSettings(Forge: new ForgeSettings(Adapter: "github", Hosts: [host])));
        _ = await profiles.Save(new LoadedProfile(profile, ProfileHash.From(new string('b', 64)), "/home/profile.yaml"), TestContext.Current.CancellationToken);
        var clock = new FakeTimeProvider(KnownInstants.Epoch);
        var services = new ServiceCollection()
            .AddSingleton<TimeProvider>(clock)
            .AddSingleton(new EffectiveForge(profiles, connections: null, clock))
            .AddSingleton<IConnectionCredentials>(_connected)
            .AddPullRequests(static _ => null);
        return (pulls is null ? services : services.AddSingleton(pulls)).BuildServiceProvider();
    }

    private sealed class CountedCredentials : IConnectionCredentials
    {
        public int Asked { get; private set; }

        public string? TokenFor(string preset, string? profilePointer)
        {
            Asked++;
            return "gho_connection";
        }

        public string? TokenOf(Connection connection) => null;
    }
}
