using Aw.Kernel.Testing;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Features.Boards;

namespace Aw.Sindri.Tests.Boards;

/// <summary>The launch check's view of the collision radar's cache (#5511 PR 4, SND-WT-011): a Terraform root another tree changed claims the launch's tree; a code overlap or no data does not.</summary>
[Lane(TestLane.Unit)]
public sealed class TerraformClaimsTests
{
    private const string Repo = "/repos/api";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static WorktreeScan Scan(string id, params string[] files) => new(id, Repo, "/w/" + id, "feat/" + id, "h", KnownInstants.Epoch, KnownInstants.Epoch, files);

    private static WorktreeChangeCache Cache(params WorktreeScan[] scans)
    {
        var cache = new WorktreeChangeCache();
        foreach (var scan in scans)
        {
            cache.Put(scan);
        }

        cache.SetRoots(Repo, WorktreeCollisionRules.RootsOf(["infra/envs/prod/backend.tf"]));
        return cache;
    }

    [Fact]
    public async Task Another_tree_in_the_same_terraform_root_is_a_claim_naming_its_branch()
    {
        var claims = new TerraformClaims(Cache(Scan("a", "infra/envs/prod/main.tf"), Scan("b", "infra/envs/prod/backend.tf")));

        var claim = await claims.Conflict("/w/a", Ct);

        Assert.Equal("infra/envs/prod", claim!.Root);
        Assert.Equal(["feat/b"], claim.Holders);
    }

    [Fact]
    public async Task A_shared_code_file_is_no_claim()
    {
        var claims = new TerraformClaims(Cache(Scan("a", "src/a.cs"), Scan("b", "src/a.cs")));

        Assert.Null(await claims.Conflict("/w/a", Ct));
    }

    [Fact]
    public async Task A_folder_the_radar_never_read_is_no_claim()
    {
        var claims = new TerraformClaims(Cache(Scan("b", "infra/envs/prod/main.tf")));

        Assert.Null(await claims.Conflict("/w/new", Ct));
    }

    [Fact]
    public async Task A_tree_alone_in_its_root_is_no_claim()
    {
        var claims = new TerraformClaims(Cache(Scan("a", "infra/envs/prod/main.tf"), Scan("b", "src/b.cs")));

        Assert.Null(await claims.Conflict("/w/a", Ct));
    }
}
