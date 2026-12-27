using Aw.Kernel.Testing;
using Aw.Sindri.Core.Sandbox;
using Aw.Sindri.Core.Sandbox.Plan;
using Req = Aw.Sindri.Testing.Sandbox.SandboxRequests;

namespace Aw.Sindri.Tests.Sandbox.Plan;

/// <summary>A step's time limit is for work nobody watches: it doesn't end a session a person brought back.</summary>
[Lane(TestLane.Unit)]
public sealed class PersonsStepWallTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Only_a_step_nobody_brought_back_by_hand_has_a_wall_time(bool byPerson)
    {
        var plan = SandboxPlanner.Build(SandboxMechanism.PassThrough, Req.WriteScope with { StepTimeout = TimeSpan.FromMinutes(45), ByPerson = byPerson });

        Assert.Equal(byPerson, plan.Value.Limits.Wall is null);
        Assert.True(plan.Value.Limits.MemoryMaxBytes > 0);
        Assert.Equal(InnerMode.Refuse, plan.Value.Policy.Mode);   // the step's rules stay: a tool they don't list is refused, not asked about
    }
}
