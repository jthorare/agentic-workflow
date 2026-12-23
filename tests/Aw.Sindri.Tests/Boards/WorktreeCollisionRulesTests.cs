using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;

namespace Aw.Sindri.Tests.Boards;

public sealed class WorktreeCollisionRulesTests
{
    private static readonly IReadOnlySet<string> _roots = WorktreeCollisionRules.RootsOf(["infra/envs/prod/backend.tf", "infra/envs/prod/main.tf", "infra/modules/vpc/main.tf"]);

    [Fact, Trait("Lane", "unit")]
    public void Two_trees_on_one_source_file_warn_with_the_path()
    {
        var found = WorktreeCollisionRules.Detect([new("b", ["src/Api/Auth.cs", "x.cs"]), new("a", ["src/Api/Auth.cs"])], _roots);

        var one = Assert.Single(found);
        Assert.Equal(("a", "b", CollisionSeverity.Warning, null), (one.First, one.Second, one.Severity, one.TerraformRoot));
        Assert.Equal(["src/Api/Auth.cs"], one.Files);
    }

    [Fact, Trait("Lane", "unit")]
    public void Two_trees_in_one_terraform_root_block_even_on_different_files()
    {
        var found = WorktreeCollisionRules.Detect([new("a", ["infra/envs/prod/main.tf"]), new("b", ["infra/envs/prod/backend.tf"])], _roots);

        var one = Assert.Single(found);
        Assert.Equal((CollisionSeverity.Blocking, "infra/envs/prod"), (one.Severity, one.TerraformRoot));
        Assert.Equal(["infra/envs/prod/backend.tf", "infra/envs/prod/main.tf"], one.Files);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_shared_module_with_no_root_marker_only_warns()
    {
        var found = WorktreeCollisionRules.Detect([new("a", ["infra/modules/vpc/main.tf"]), new("b", ["infra/modules/vpc/main.tf"])], _roots);

        Assert.Equal(CollisionSeverity.Warning, Assert.Single(found).Severity);
    }

    [Fact, Trait("Lane", "unit")]
    public void Trees_on_different_files_and_roots_do_not_collide()
        => Assert.Empty(WorktreeCollisionRules.Detect([new("a", ["a.cs", "infra/envs/prod/main.tf"]), new("b", ["b.cs"])], _roots));

    [Fact, Trait("Lane", "unit")]
    public void Claimants_name_the_trees_inside_the_root()
    {
        var claimed = WorktreeCollisionRules.Claimants([new("a", ["infra/envs/prod/main.tf"]), new("b", ["x.cs"])], _roots, "infra/envs/prod");

        Assert.Equal(["a"], claimed);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_nested_root_wins_and_a_sibling_prefix_is_not_inside_it()
    {
        var roots = WorktreeCollisionRules.RootsOf(["infra/backend.tf", "infra/envs/prod/backend.tf"]);

        Assert.Empty(WorktreeCollisionRules.Detect([new("a", ["infra/x.tf"]), new("b", ["infra/envs/prod/main.tf"])], roots));
        Assert.Empty(WorktreeCollisionRules.Detect([new("a", ["infra/envs/prod2/main.tf"]), new("b", ["infra/envs/prod/main.tf"])], roots));
    }

    [Fact, Trait("Lane", "unit")]
    public void A_marker_at_the_repo_root_makes_the_whole_repo_one_root()
    {
        var roots = WorktreeCollisionRules.RootsOf(["backend.tf"]);

        var one = Assert.Single(WorktreeCollisionRules.Detect([new("a", ["x.cs"]), new("b", ["y.cs"])], roots));
        Assert.Equal((CollisionSeverity.Blocking, ""), (one.Severity, one.TerraformRoot));
    }

    [Fact, Trait("Lane", "unit")]
    public void Back_slash_paths_match_like_slash_paths()
    {
        var roots = WorktreeCollisionRules.RootsOf(["infra\\prod\\.terraform.lock.hcl"]);

        Assert.Equal(CollisionSeverity.Blocking, Assert.Single(WorktreeCollisionRules.Detect([new("a", ["infra/prod/a.tf"]), new("b", ["infra\\prod\\b.tf"])], roots)).Severity);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_null_file_list_counts_as_empty()
    {
        Assert.Empty(WorktreeCollisionRules.Detect([new("a", null!), new("b", ["x.cs"])], _roots));
        Assert.Empty(WorktreeCollisionRules.Claimants([new("a", null!)], _roots, "infra/envs/prod"));
    }

    [Fact, Trait("Lane", "unit")]
    public void Two_trees_with_one_name_never_pair_against_each_other()
        => Assert.Empty(WorktreeCollisionRules.Detect([new("api", ["a.cs"]), new("api", ["a.cs"])], _roots));

    [Fact, Trait("Lane", "unit")]
    public void Trees_that_share_a_display_name_still_pair_by_their_ids()
    {
        var found = WorktreeCollisionRules.Detect([new("wt_000000000001", ["a.cs"]), new("wt_000000000002", ["a.cs"])], _roots);

        var one = Assert.Single(found);
        Assert.Equal(("wt_000000000001", "wt_000000000002"), (one.First, one.Second));
    }
}
