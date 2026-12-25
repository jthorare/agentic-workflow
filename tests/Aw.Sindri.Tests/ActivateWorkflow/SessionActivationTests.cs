using Aw.Kernel.Ids;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Features.ActivateWorkflow;
using Aw.Sindri.Features.PauseWorkflow;
using Aw.Sindri.Tests.WorkflowWrites;
using static Aw.Sindri.Tests.WorkflowWrites.WorkflowWriteRig;

namespace Aw.Sindri.Tests.ActivateWorkflow;

/// <summary>A session and the owner can each activate and pause a workflow through the service; a session also resumes it after a pause.</summary>
[Lane(TestLane.Unit)]
public sealed class SessionActivationTests : IDisposable
{
    private readonly WorkflowWriteRig _rig = new();

    public void Dispose() => _rig.Dispose();

    private IDisposable EnterSession()
    {
        var launch = LaunchId.From("LCH-" + new string('0', 31) + "1");
        return _rig.Harness.Callers.Enter(new CallerContext(CallerClass.Session, Terminal: false, "session:launch:" + launch.Value, _rig.Harness.Ids.New<CommandId>(), _rig.Harness.Ids.New<CorrelationId>(), Repo: null, launch));
    }

    private IDisposable EnterHuman() =>
        _rig.Harness.Callers.Enter(new CallerContext(CallerClass.Human, Terminal: true, "human:cli", _rig.Harness.Ids.New<CommandId>(), _rig.Harness.Ids.New<CorrelationId>(), Repo: null));

    private ActivateWorkflowService Activate() => new(_rig.Workflows, _rig.Checker, _rig.Log, _rig.Harness.Callers);

    private PauseWorkflowService Pause() => new(_rig.Workflows, _rig.Log, _rig.Harness.Callers);

    [Fact]
    public async Task A_session_can_activate_the_latest_revision_and_resume_after_a_pause()
    {
        await _rig.Seed();
        using var caller = EnterSession();

        var result = await Activate().Handle(new ActivateWorkflowRequest(Slug, Revision: null, "session:s1"), Token);

        Assert.True(result.IsSuccess);
        Assert.Equal(1, (await _rig.Workflows.Get(Id, Token)).Value.ActiveRevision);
        _ = (await _rig.Workflows.Pause(Id, Token)).Value;
        using var nextCommand = EnterSession();
        var resumed = await Activate().Handle(new ActivateWorkflowRequest(Slug, 1, "session:s1"), Token);
        Assert.True(resumed.IsSuccess);
        Assert.Equal(1, (await _rig.Workflows.Get(Id, Token)).Value.ActiveRevision);
        Assert.Equal(2, _rig.Recorded(EventTypes.WorkflowActivated).Count);
    }

    [Fact]
    public async Task The_owner_still_activates_and_pauses()
    {
        await _rig.Seed();
        using var caller = EnterHuman();

        var on = await Activate().Handle(new ActivateWorkflowRequest(Slug, Revision: null, "human:cli"), Token);
        var off = await Pause().Handle(new PauseWorkflowRequest(Slug, "human:cli"), Token);

        Assert.True(on.IsSuccess);
        Assert.True(off.IsSuccess);
        Assert.Null((await _rig.Workflows.Get(Id, Token)).Value.ActiveRevision);
    }
}
