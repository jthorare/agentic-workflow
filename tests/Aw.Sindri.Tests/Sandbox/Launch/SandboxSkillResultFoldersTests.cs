using Aw.Kernel.Testing;
using Aw.Sindri.Infrastructure.Sandbox.Launch;

namespace Aw.Sindri.Tests.Sandbox.Launch;

/// <summary>The result folders of a launch on this box: the state folders are named by the repo's slug, as AW_DIR is (issue 4967).</summary>
[Lane(TestLane.Unit)]
public sealed class SandboxSkillResultFoldersTests
{
    [Fact]
    public async Task The_folders_are_the_worktree_the_run_folder_and_the_repos_two_state_folders()
    {
        var inputs = new SandboxLaunchStagesTests.StubInputs("/tmp/aw-result-folders");

        var folders = await new SandboxSkillResultFolders(inputs).For("/work/web", "/work/web-wt", "/run", TestContext.Current.CancellationToken);

        var state = inputs.Host().StateDir.TrimEnd('/');
        Assert.Equal(["/work/web-wt", "/run", $"{state}/web", $"{state}/bugfix/web"], folders);
    }
}
