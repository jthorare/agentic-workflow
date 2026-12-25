using Aw.Kernel.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Setup;
using Aw.Sindri.Features.OnboardRepo;
using Aw.Sindri.Features.Scrub;
using Aw.Sindri.Infrastructure.Setup;
using Aw.Sindri.Tests.Workflow.Effects;

namespace Aw.Sindri.Tests.Setup;

/// <summary>What doctor is told about a repo's pre-push hook, read from a real repo.</summary>
[Lane(TestLane.Integration)]
public sealed class RepoHookStatesTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(null, false)]
    [InlineData("#!/bin/sh\nexit 0\n", true)]
    [InlineData("#!/bin/sh\n" + RepoHookState.PrePushMarker + "\nexit 0\n", false)]
    public async Task Only_a_pre_push_hook_that_is_not_sindris_counts_as_the_repos_own(string? hook, bool own)
    {
        using var repo = await TempGitRepo.Create();
        _ = await repo.Git("config", "core.hooksPath", ".git/hooks");
        if (hook is not null)
        {
            var hooks = Directory.CreateDirectory(Path.Combine(repo.Path, ".git", "hooks")).FullName;
            await File.WriteAllTextAsync(Path.Combine(hooks, "pre-push"), hook, Token);
        }

        var slice = new SliceHarness();
        var profile = new SindriProfile(1, "tester", Repos: [new RepoEntry("web", repo.Path)]);
        slice.Profiles.Live = new LoadedProfile(profile, ProfileHashing.Of(AwJson.Serialize(profile, SliceHarness.Json)), "/home/profile.yaml");
        var git = new GitPreCommit();

        var states = await new RepoHookStates(slice.Profiles, new PreCommitInstaller(git), git).Read(Token);

        Assert.Equal(own, Assert.Single(states).OwnPrePush);
    }
}
