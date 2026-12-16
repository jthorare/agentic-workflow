using Aw.CodeIndex.Infrastructure.Snapshot;
using Aw.CodeIndex.Testing;

namespace Aw.CodeIndex.Tests.Snapshot;

[Trait("Lane", "integration")]
public sealed class GitRepoDiffContractTests : RepoDiffContract
{
    protected override ArrangedDiff Arrange(RepoLayout before, RepoLayout after)
    {
        var builder = A.GitRepo();
        foreach (var (path, text) in before.Files)
        {
            _ = builder.WithFile(path, text);
        }

        var repo = builder.Build();
        var first = repo.Head;
        _ = repo.Git("checkout", "-q", "-b", "feature");
        foreach (var gone in before.Files.Keys.Except(after.Files.Keys, StringComparer.Ordinal))
        {
            _ = repo.Git("rm", "-q", gone);
        }

        foreach (var (path, text) in after.Files)
        {
            repo.WriteFile(path, text);
        }

        return new ArrangedDiff(new GitRepoDiff(), repo.Path, first, repo.Commit("branch"), repo);
    }
}
