using Aw.CodeIndex.Testing;

namespace Aw.CodeIndex.Tests.Snapshot;

[Trait("Lane", "unit")]
public sealed class FakeRepoDiffContractTests : RepoDiffContract
{
    private const string Checkout = "/work/fixture";

    protected override ArrangedDiff Arrange(RepoLayout before, RepoLayout after)
    {
        var (first, second) = (Commit('1'), Commit('2'));
        var diff = new FakeRepoDiff()
            .WithCheckout(Checkout, Checkout)
            .WithCommit("main", first, before.Files)
            .WithCommit("refs/heads/main", first, before.Files)
            .WithCommit("HEAD", second, after.Files);
        return new ArrangedDiff(diff, Checkout, first, second, Cleanup: null);
    }
}
