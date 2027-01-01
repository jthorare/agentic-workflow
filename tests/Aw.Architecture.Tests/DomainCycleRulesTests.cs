using Aw.Architecture.Tests.Rules;

namespace Aw.Architecture.Tests;

[Trait("Lane", "integration")]
public sealed class DomainCycleRulesTests
{
    [Fact]
    public void Sandbox_Launch_and_Boards_have_zero_cross_domain_cycles()
    {
        var violations = DomainCycleRules.Violations(Production.Edges).ToList();
        Assert.True(violations.Count == 0, string.Join(Environment.NewLine, violations));
    }

    [Theory]
    [InlineData("Core.Sandbox.Plan", "Core.Launch", "LaunchRequest")]
    [InlineData("Host.Sandbox", "Core.Views", "IViewReader")]
    [InlineData("Host.Sandbox", "Core.Views", "IViewLookup")]
    [InlineData("Core.CardContracts", "Core.Profile", "IApprovedProfile")]
    [InlineData("Core.CardContracts", "Core.Views", "IBoardViewReader")]
    [InlineData("Core.CardContracts", "Core.Reviews", "ReviewCi")]
    [InlineData("Core.CardContracts", "Core.Launches", "LaunchRow")]
    [InlineData("Infrastructure.Launch", "Core.Boards", "CardReplySend")]
    [InlineData("Features.Boards", "Core.Views", "IViewReader")]
    [InlineData("Infrastructure.Boards", "Infrastructure.Ledger", "SqliteLedger")]
    [InlineData("Infrastructure.Registration", "Infrastructure.Boards", "SqliteCardWakes")]
    [InlineData("Infrastructure.Workflows.Activities", "Core.Boards", "BoardCardRow")]
    public void Reverse_dependencies_are_rejected(string from, string to, string target) =>
        Assert.True(DomainCycleRules.Forbidden("Aw.Sindri." + from, "Aw.Sindri." + to, target));
}
