using Aw.Sindri.Core.Boards;

namespace Aw.Sindri.Tests.Boards;

public sealed class WorktreeCollisionRulesTests
{
    private static readonly IReadOnlySet<string> _roots = WorktreeCollisionRules.RootsOf(["infra/envs/prod/backend.tf", "infra/envs/prod/main.tf", "infra/modules/vpc/main.tf"]);

    [Fact]
    public void Two_trees_on_one_source_file_warn_with_the_path()
    {
        var found = WorktreeCollisionRules.Detect([new("b", ["src/Api/Auth.cs", "x.cs"]), new("a", ["src/Api/Auth.cs"])], _roots);

        var one = Assert.Single(found);
        Assert.Equal(("a", "b", CollisionSeverity.Warning, null), (one.First, one.Second, one.Severity, one.TerraformRoot));
        Assert.Equal(["src/Api/Auth.cs"], one.Files);
    }

    [Fact]
    public void Two_trees_in_one_terraform_root_block_even_on_different_files()
    {
        var found = WorktreeCollisionRules.Detect([new("a", ["infra/envs/prod/main.tf"]), new("b", ["infra/envs/prod/backend.tf"])], _roots);

        var one = Assert.Single(found);
        Assert.Equal((CollisionSeverity.Blocking, "infra/envs/prod"), (one.Severity, one.TerraformRoot));
        Assert.Equal(["infra/envs/prod/backend.tf", "infra/envs/prod/main.tf"], one.Files);
    }

    [Fact]
    public void A_shared_module_with_no_root_marker_only_warns()
    {
        var found = WorktreeCollisionRules.Detect([new("a", ["infra/modules/vpc/main.tf"]), new("b", ["infra/modules/vpc/main.tf"])], _roots);

        Assert.Equal(CollisionSeverity.Warning, Assert.Single(found).Severity);
    }

    [Fact]
    public void Trees_on_different_files_and_roots_do_not_collide()
        => Assert.Empty(WorktreeCollisionRules.Detect([new("a", ["a.cs", "infra/envs/prod/main.tf"]), new("b", ["b.cs"])], _roots));

    [Fact]
    public void Claimants_name_the_trees_inside_the_root()
    {
        var claimed = WorktreeCollisionRules.Claimants([new("a", ["infra/envs/prod/main.tf"]), new("b", ["x.cs"])], _roots, "infra/envs/prod");

        Assert.Equal(["a"], claimed);
    }
}
