using Aw.Architecture.Tests.Rules;

namespace Aw.Architecture.Tests;

/// <summary>ARCH-JSON-CLOSED-001 (issue 5664) over the real file, and the rule proven on made-up text.</summary>
[Trait("Lane", "integration")]
public sealed class ClosedContextTests
{
    [Fact]
    public void The_first_Sindri_JSON_context_takes_no_new_row()
    {
        var context = File.ReadAllText(Path.Combine(Solution.RepoRoot, "src", "Sindri", "Aw.Sindri.Host", "SindriJsonContext.cs"));
        var allowed = File.ReadAllLines(Path.Combine(Solution.RepoRoot, "tests", "Aw.Architecture.Tests", "ClosedSindriJsonContext.txt"));
        Assert.Contains("[JsonSerializable(", context, StringComparison.Ordinal);

        Verify.None(ClosedContextRules.Check(context, allowed));
    }

    [Theory]
    [InlineData("[JsonSerializable(typeof(Old)), JsonSerializable(typeof(Made.Up))]")]
    [InlineData("[JsonSerializable(typeof(Made.Up), TypeInfoPropertyName = \"Other\")]")]
    public void A_new_row_is_reported(string row) =>
        Verify.Exactly(ClosedContextRules.Check(row, ["Old"]), ClosedContextRules.Id, "a new row for Made.Up");

    [Fact]
    public void A_removed_row_is_not_reported() =>
        Verify.None(ClosedContextRules.Check("[JsonSerializable(typeof(Old))]", ["Old", "Removed"]));
}
