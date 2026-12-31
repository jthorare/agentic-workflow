using Aw.Kernel.Testing;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Launch;

namespace Aw.Sindri.Tests.Boards;

[Lane(TestLane.Unit)]
public sealed class CardAgentsTests
{
    [Theory]
    [InlineData("codex", LaunchState.Started, null, false)]
    [InlineData("codex", LaunchState.Started, "run", true)]
    [InlineData("codex", LaunchState.Requested, null, true)]
    [InlineData("antigravity", LaunchState.Started, null, true)]
    [InlineData("claude-code", LaunchState.Started, null, false)]
    public void Column_skills_have_a_separate_rule_for_live_codex(string agent, LaunchState state, string? run, bool refused)
    {
        var row = new LaunchRow(A.FirstLaunchId, A.FirstItemId, Repo: null, LaunchMode.Open, AgentId.From(agent), "click", state,
            KnownInstants.Epoch, OutcomeAt: null, Code: null, Message: null, Stage: null, SessionId: null, ReportedSessionId: null,
            TabTitle: null, Viewer: null, Late: false, Attach: [], CatalogSource: null, ArgvHash: null, Ended: null, new LaunchStep(Run: run), Sequence: 1);

        Assert.Equal(refused, CardAgents.WaitsInTerminal(row, agent, new FakeLaunchFiles()));
        Assert.Equal(!string.Equals(agent, "claude-code", StringComparison.Ordinal), CardAgents.OnlyInTerminal(reportsTurnEnds: false, agent));
    }
}
