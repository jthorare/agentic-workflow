using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Infrastructure.Forge;
using Aw.Sindri.Infrastructure.Processes;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Connections;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Forge;

[Lane(TestLane.Unit)]
public sealed class GitForgeReposTests
{
    [Fact]
    public async Task A_github_workspace_is_accepted_when_connected_github_fallback_is_active()
    {
        var ct = TestContext.Current.CancellationToken;
        var profiles = new InMemoryProfiles();
        _ = await profiles.Save(new LoadedProfile(new SindriProfile(1, "thor"), ProfileHash.From(new string('b', 64)), "/home/profile.yaml"), ct);
        var store = new InMemoryConnectionStore();
        _ = (await store.Insert(ConnectionSamples.Oauth(ConnectionSamples.Name("github", "work")), ct)).Value;
        var repos = new GitForgeRepos(new FakeOriginRunner("git@github.com:acme/widgets.git\n"), new EffectiveForge(profiles, store, new FakeTimeProvider(KnownInstants.Epoch)));

        var result = await repos.OfWorkspace("/work/widgets", ct);

        Assert.Equal(new PullRepo("github.com", "acme", "widgets"), result.Value);
    }

    [Fact]
    public async Task A_github_workspace_is_refused_when_no_forge_and_no_github_connection_exist()
    {
        var ct = TestContext.Current.CancellationToken;
        var profiles = new InMemoryProfiles();
        _ = await profiles.Save(new LoadedProfile(new SindriProfile(1, "thor"), ProfileHash.From(new string('b', 64)), "/home/profile.yaml"), ct);
        var repos = new GitForgeRepos(new FakeOriginRunner("https://github.com/acme/widgets.git\n"), new EffectiveForge(profiles, new InMemoryConnectionStore(), new FakeTimeProvider(KnownInstants.Epoch)));

        var result = await repos.OfWorkspace("/work/widgets", ct);

        Assert.Equal(SindriErrors.ForgeRefused.Code, result.Error.Code);
    }

    private sealed class FakeOriginRunner(string output) : IToolRunner
    {
        public ToolRun Run(string fileName, IReadOnlyList<string> arguments, TimeSpan timeout, ToolRunOptions? options = null, CancellationToken cancellationToken = default)
            => new(ToolOutcome.Exited, ExitCode: 0, Output: output, Error: string.Empty);
    }
}
