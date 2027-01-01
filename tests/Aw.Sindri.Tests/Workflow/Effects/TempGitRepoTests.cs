using Aw.Kernel.Testing;

namespace Aw.Sindri.Tests.Workflow.Effects;

/// <summary>TempGitRepo supplies a host-independent git identity without polluting the repo's local config.</summary>
[Lane(TestLane.Integration)]
public sealed class TempGitRepoTests
{
    [Fact]
    public async Task Commits_and_commit_tree_use_isolated_test_identity_without_writing_local_config()
    {
        using var repo = await TempGitRepo.Create();

        _ = await repo.Git("commit", "-q", "--allow-empty", "-m", "made here");
        var committed = await repo.Git("log", "-1", "--format=%an <%ae>|%cn <%ce>");
        var treeCommit = await repo.Git("commit-tree", "HEAD^{tree}", "-p", "HEAD", "-m", "fetched");
        var treeIdent = await repo.Git("log", "-1", "--format=%an <%ae>|%cn <%ce>", treeCommit);
        var localConfig = await repo.Git("config", "--local", "--list");

        Assert.Equal("test <test@example.invalid>|test <test@example.invalid>", committed);
        Assert.Equal("test <test@example.invalid>|test <test@example.invalid>", treeIdent);
        Assert.DoesNotContain("user.name=", localConfig, StringComparison.Ordinal);
        Assert.DoesNotContain("user.email=", localConfig, StringComparison.Ordinal);
        Assert.Equal("true", await repo.Git("config", "--get", "user.useConfigOnly"));
    }

    [Fact]
    public async Task Explicit_identity_overrides_the_default_and_clearing_it_refuses_host_autodetection()
    {
        using var repo = await TempGitRepo.Create();

        _ = await repo.Git("-c", "user.name=other", "-c", "user.email=other@example.invalid", "commit", "-q", "--allow-empty", "-m", "custom");
        var author = await repo.Git("log", "-1", "--format=%an <%ae>");
        var (exit, _, _) = await repo.Run("-c", "user.name=", "-c", "user.email=", "commit", "-q", "--allow-empty", "-m", "empty");

        Assert.Equal("other <other@example.invalid>", author);
        Assert.NotEqual(0, exit);
    }
}
