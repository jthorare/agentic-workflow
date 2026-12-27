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
    [InlineData(false, false, true)]   // the step itself
    [InlineData(true, false, false)]   // a person's Resume
    [InlineData(true, true, true)]     // back to take a waiting message
    public void A_step_keeps_its_wall_time_unless_a_person_asked_for_it_back(bool byPerson, bool forMessage, bool walled)
    {
        var plan = SandboxPlanner.Build(SandboxMechanism.PassThrough, Req.WriteScope with { StepTimeout = TimeSpan.FromMinutes(45), ByPerson = byPerson, KeepsStepTime = forMessage });

        Assert.Equal(walled, plan.Value.Limits.Wall is not null);
        Assert.True(plan.Value.Limits.MemoryMaxBytes > 0);
        Assert.Equal(InnerMode.Refuse, plan.Value.Policy.Mode);   // the step's rules stay: a tool they don't list is refused, not asked about
    }
}
