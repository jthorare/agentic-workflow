using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Profile;

namespace Aw.Sindri.Tests.Profile;

/// <summary>The 'worktrees:' block: the strategy is git_worktree or clove, the root an absolute or '~/' folder with no '..'; a bad value is SND-PROFILE-002 with the key path.</summary>
[Lane(TestLane.Unit)]
public sealed class WorktreeRulesTests
{
    private static SindriProfile With(string? strategy = null, string? root = null) => new(1, "thor", Worktrees: new WorktreeSettings(strategy, root));

    [Theory]
    [InlineData(null, null)]
    [InlineData("git_worktree", null)]
    [InlineData("clove", "~/repos/aw-wt")]
    [InlineData(null, "/srv/worktrees")]
    public void A_known_strategy_and_a_clean_root_are_accepted(string? strategy, string? root) =>
        Assert.True(ProfileRules.Check(With(strategy, root)).IsSuccess);

    [Fact]
    public void An_unknown_strategy_is_SND_PROFILE_002_naming_worktrees_strategy()
    {
        var error = ProfileRules.Check(With("svn")).Error;

        Assert.Equal(SindriErrors.ProfileInvalid.Code, error.Code);
        Assert.Contains("worktrees.strategy", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("relative/wt")]
    [InlineData("/srv/../etc")]
    [InlineData("~user/wt")]
    public void A_root_that_is_not_absolute_or_climbs_is_SND_PROFILE_002_naming_worktrees_root(string root)
    {
        var error = ProfileRules.Check(With(root: root)).Error;

        Assert.Equal(SindriErrors.ProfileInvalid.Code, error.Code);
        Assert.Contains("worktrees.root", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Only_clove_turns_clove_on()
    {
        Assert.True(WorktreeSettings.UsesClove(new WorktreeSettings(WorktreeSettings.Clove)));
        Assert.False(WorktreeSettings.UsesClove(new WorktreeSettings(WorktreeSettings.GitWorktree)));
        Assert.False(WorktreeSettings.UsesClove(settings: null));
    }
}
