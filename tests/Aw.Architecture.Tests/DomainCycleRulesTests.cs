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

    [Fact]
    public void Generated_registrations_can_name_board_implementations_but_feature_callers_cannot()
    {
        const string features = "Aw.Sindri.Features";
        const string boards = "Aw.Sindri.Features.Boards";
        Assert.False(DomainCycleRules.Forbidden(features, boards, "BoardCards", "GeneratedServiceCollectionExtensions"));
        Assert.True(DomainCycleRules.Forbidden(features, "Aw.Sindri.Core.Boards", "BoardNumbersFold", "GeneratedServiceCollectionExtensions"));
        Assert.True(DomainCycleRules.Forbidden(features, boards, "BoardCards", "CardLookup"));
        Assert.True(DomainCycleRules.Forbidden(features + ".Mate", boards, "BoardCards", "GeneratedServiceCollectionExtensions"));
    }

    [Theory]
    [InlineData("Ui.Api", "Contracts.Boards", "BoardView")]
    [InlineData("Contracts.Projects.Http", "Contracts.Boards.Http", "ProjectCard")]
    public void A_board_record_on_the_wire_may_be_read_by_any_domain(string from, string to, string target) =>
        Assert.False(DomainCycleRules.Forbidden("Aw.Sindri." + from, "Aw.Sindri." + to, target));

    [Theory]
    [InlineData("Core.Sandbox.Plan", "Core.Launch", "LaunchRequest")]
    [InlineData("Contracts.Sessions", "Core.Boards", "BoardNumbersFold")]
    [InlineData("Ui.Api", "Features.Boards", "BoardCards")]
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
