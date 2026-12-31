using Aw.Kernel.Testing;
using Aw.Sindri.Features.IssueChallenge;

namespace Aw.Sindri.Tests.AppConfirm;

/// <summary>Issuing a terminal challenge: no action form is left (the recipe ones went with the engine, the profile one with the approval), so every text is refused.</summary>
[Lane(TestLane.Unit)]
public sealed class IssueChallengeTests
{
    [Theory]
    [InlineData("approve profile 0a1b2c")]
    [InlineData("approve-all 0a1b2c")]
    public async Task The_terminal_route_issues_no_challenge(string action)
    {
        var issued = await new IssueChallengeService().Handle(new IssueChallengeRequest(action), TestContext.Current.CancellationToken);

        Assert.Equal("SND-CLI-003", issued.Error.Code);
    }
}
