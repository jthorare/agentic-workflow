using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Worktrees;

namespace Aw.Sindri.Tests.Worktrees;

/// <summary>The host commit's request: an absolute worktree, a message with no forged trailer, and worktree-relative paths that can't be read as options or reach into .git.</summary>
[Lane(TestLane.Unit)]
public sealed class HostGitCommitRequestTests
{
    private static HostGitCommitRequest Request(string message = "fix: a thing", params string[] paths) => new("/work/web.clove/feat-x", message, paths.Length == 0 ? ["src/a.cs"] : paths);

    [Fact]
    public void A_plain_request_is_valid() => Assert.Null(Request().Validate());

    [Fact]
    public void A_co_author_trailer_is_allowed() => Assert.Null(Request("fix: a thing\n\nCo-Authored-By: Claude <noreply@anthropic.com>").Validate());

    [Theory]
    [InlineData("fix\n\nSigned-off-by: Owner <o@example.com>")]
    [InlineData("fix\n\nSindri-Run: wf/x/1")]
    [InlineData("fix\n\nsindri-approved: yes")]
    public void A_forged_trailer_is_SND_WT_001(string message) => Assert.Equal(SindriErrors.WorktreeInvalid.Code, Request(message).Validate()?.Code);

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("fix\u0000hidden")]
    public void An_empty_or_control_character_message_is_SND_WT_001(string message) => Assert.Equal(SindriErrors.WorktreeInvalid.Code, Request(message).Validate()?.Code);

    [Theory]
    [InlineData("--amend")]
    [InlineData("-a")]
    [InlineData("/etc/passwd")]
    [InlineData("../other/file")]
    [InlineData(".git/config")]
    [InlineData("sub/.GIT/hooks/pre-commit")]
    [InlineData(":(top)x")]
    public void A_path_that_is_an_option_absolute_climbs_or_reaches_git_is_SND_WT_001(string path) =>
        Assert.Equal(SindriErrors.WorktreeInvalid.Code, Request("fix", path).Validate()?.Code);

    [Fact]
    public void No_path_is_SND_WT_001() => Assert.Equal(SindriErrors.WorktreeInvalid.Code, new HostGitCommitRequest("/w", "fix", []).Validate()?.Code);

    [Fact]
    public void A_relative_worktree_is_SND_WT_001() => Assert.Equal(SindriErrors.WorktreeInvalid.Code, new HostGitCommitRequest("w/x", "fix", ["a"]).Validate()?.Code);
}
