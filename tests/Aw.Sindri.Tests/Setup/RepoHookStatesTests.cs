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
        var states = await Read(hook);

        Assert.Equal(own, Assert.Single(states).OwnPrePush);
    }

    [Theory]
    [InlineData("#!/bin/sh\nexit 0\n", false)]
    [InlineData("#!/bin/sh\n# sindri scrub --pushed is left for later\nexit 0\n", false)]
    [InlineData("#!/bin/sh\nwhile read -r l lsha r rsha; do\n  sindri scrub --pushed \"$lsha:$rsha\" || exit 1\ndone\n", true)]
    [InlineData("#!/bin/sh\n" + RepoHookState.PrePushMarker + "\nsindri scrub --pushed \"$@\"\n", false)]
    public async Task An_own_pre_push_hook_counts_when_a_line_that_is_not_a_comment_names_the_scan(string hook, bool scans)
    {
        var states = await Read(hook);

        Assert.Equal(scans, Assert.Single(states).OwnPrePushScans);
    }

    private static async Task<IReadOnlyList<RepoHookState>> Read(string? hook)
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

        return await new RepoHookStates(slice.Profiles, new PreCommitInstaller(git), git).Read(Token);
    }
}
