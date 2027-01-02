using Aw.Sindri.Core.Worktrees;
using Aw.Sindri.Tests.Workflow.Effects;

namespace Aw.Sindri.Tests.Worktrees;

/// <summary>The contract every <see cref="IBuildOutput"/> honours: it deletes what a build makes again, and nothing a person or git keeps.</summary>
public abstract class BuildOutputContract
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>Gets the port under test.</summary>
    protected abstract IBuildOutput Output { get; }

    [Fact]
    public async Task A_tree_that_was_never_built_holds_no_output()
    {
        using var repo = await TempGitRepo.Create();

        Assert.False(Output.Has(repo.Path));
        Assert.False(await Output.Delete(repo.Path, Token));
    }

    [Fact]
    public async Task Delete_removes_the_build_and_keeps_what_lies_beside_it()
    {
        using var repo = await TempGitRepo.Create();
        Write(repo, ".gitignore", "artifacts/");
        Write(repo, "artifacts/obj/project.assets.json");
        Write(repo, "artifacts/bin/app.dll");
        Write(repo, "artifacts/proof/shot.png");
        Assert.True(Output.Has(repo.Path));

        Assert.True(await Output.Delete(repo.Path, Token));

        Assert.False(Output.Has(repo.Path));
        Assert.False(Directory.Exists(Path.Combine(repo.Path, "artifacts", "bin")));
        Assert.True(File.Exists(Path.Combine(repo.Path, "artifacts", "proof", "shot.png")));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Output_that_git_does_not_ignore_or_that_it_tracks_stays(bool tracked)
    {
        using var repo = await TempGitRepo.Create();
        Write(repo, "artifacts/obj/project.assets.json");
        if (tracked)
        {
            _ = await repo.Git("add", "artifacts");
            Write(repo, ".gitignore", "artifacts/");
        }

        Assert.False(await Output.Delete(repo.Path, Token));

        Assert.True(File.Exists(Path.Combine(repo.Path, "artifacts", "obj", "project.assets.json")));
    }

    private static void Write(TempGitRepo repo, string path, string text = "x")
    {
        var full = Path.Combine(repo.Path, path);
        _ = Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, text);
    }
}
