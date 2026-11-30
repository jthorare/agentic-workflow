using Aw.Kernel.Services;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Validation;
using Aw.Sindri.Features.ApplyWorkflowOps;
using Aw.Sindri.Features.Commands;
using Aw.Sindri.Features.ReplaceWorkflow;
using Aw.Sindri.Host.Catalog;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.Commands.Chain;
using Microsoft.Extensions.DependencyInjection;
using static Aw.Sindri.Tests.WorkflowWrites.WorkflowWriteRig;

namespace Aw.Sindri.Tests.WorkflowWrites;

/// <summary>
/// Apply-ops and replace compile every code node in their draft check, before the command gate (#3571, #4531); the gate is taken for the write only, and the workflow is read again inside it.
/// A revision that moved or a workflow that was archived while the compile ran is refused there, and the command gate is free while the compile runs (#4532).
/// </summary>
[Lane(TestLane.Unit)]
public sealed class WorkflowWriteCompileGateTests : IDisposable
{
    private const string Rename = "[{\"op\":\"rename\",\"node\":\"tell\",\"to\":\"announce\"}]";

    private readonly WorkflowWriteRig _rig = new();

    private static CallerContext Human => A.Caller().AtTerminal().Client(ClientLabel.Cli).Build();

    public void Dispose() => _rig.Dispose();


    // Waits until the command is inside its compile, does what the test says meanwhile, lets the compile finish, and returns the command's answer.
    private static async Task<T> Run<T>(SlowChecker slow, Task<T> work, Func<Task> whileCompiling)
    {
        await slow.Entered.Task.WaitAsync(TimeSpan.FromSeconds(10), TimeProvider.System, Token);
        try
        {
            await whileCompiling().ConfigureAwait(false);
        }
        finally
        {
            slow.Release.SetResult();
        }

        return await work.WaitAsync(TimeSpan.FromSeconds(10), TimeProvider.System, Token).ConfigureAwait(false);
    }

    [Fact]
    public async Task Apply_ops_with_a_revision_bumped_during_the_compile_is_stale_and_names_the_current_revision()
    {
        await _rig.Seed();
        var slow = new SlowChecker(_rig.Checker);
        var service = new ApplyWorkflowOpsService(_rig.Workflows, slow, _rig.Log, new StartSession.OpenGate());
        var work = service.Handle(new ApplyWorkflowOpsRequest(Slug, 1, Rename, "owner"), Token).AsTask();

        var result = await Run(slow, work, async () => _ = (await _rig.Workflows.Save(Id, 1, SampleGraph(), "owner", Token)).Value);

        Assert.Equal(SindriErrors.GraphStaleRevision.Code, result.Error.Code);
        Assert.Equal(2, result.Error.Extensions!.Single().Value.GetInt32());
        Assert.Equal(2, (await _rig.Workflows.Get(Id, Token)).Value.LatestRevision);   // nothing of the edit was written
    }

    [Fact]
    public async Task Apply_ops_on_a_workflow_archived_during_the_compile_is_refused_as_archived()
    {
        await _rig.Seed();
        var slow = new SlowChecker(_rig.Checker);
        var service = new ApplyWorkflowOpsService(_rig.Workflows, slow, _rig.Log, new StartSession.OpenGate());
        var work = service.Handle(new ApplyWorkflowOpsRequest(Slug, 1, Rename, "owner"), Token).AsTask();

        var result = await Run(slow, work, async () => _ = (await _rig.Workflows.Archive(Id, Token)).Value);

        Assert.Equal(SindriErrors.GraphArchived.Code, result.Error.Code);
        Assert.Equal(1, (await _rig.Workflows.Get(Id, Token)).Value.LatestRevision);
    }

    [Fact]
    public async Task Replace_with_a_revision_bumped_during_the_compile_is_stale_and_names_the_current_revision()
    {
        await _rig.Seed();
        var slow = new SlowChecker(_rig.Checker);
        var service = new ReplaceWorkflowService(_rig.Workflows, slow, _rig.Log, new StartSession.OpenGate());
        var work = service.Handle(new ReplaceWorkflowRequest(Slug, 1, GraphJson.Write(SampleGraph()), "owner"), Token).AsTask();

        var result = await Run(slow, work, async () => _ = (await _rig.Workflows.Save(Id, 1, SampleGraph(), "owner", Token)).Value);

        Assert.Equal(SindriErrors.GraphStaleRevision.Code, result.Error.Code);
        Assert.Equal(2, result.Error.Extensions!.Single().Value.GetInt32());
        Assert.Equal(2, (await _rig.Workflows.Get(Id, Token)).Value.LatestRevision);
    }

    [Fact]
    public async Task Replace_on_a_workflow_archived_during_the_compile_is_refused_as_archived()
    {
        await _rig.Seed();
        var slow = new SlowChecker(_rig.Checker);
        var service = new ReplaceWorkflowService(_rig.Workflows, slow, _rig.Log, new StartSession.OpenGate());
        var work = service.Handle(new ReplaceWorkflowRequest(Slug, 1, GraphJson.Write(SampleGraph()), "owner"), Token).AsTask();

        var result = await Run(slow, work, async () => _ = (await _rig.Workflows.Archive(Id, Token)).Value);

        Assert.Equal(SindriErrors.GraphArchived.Code, result.Error.Code);
        Assert.Equal(1, (await _rig.Workflows.Get(Id, Token)).Value.LatestRevision);
    }

    [Fact]
    public async Task A_command_does_not_wait_for_the_compile_behind_an_apply_ops_that_compiles_slowly()
    {
        using var inner = new WorkflowWriteRig();
        var slow = new SlowChecker(inner.Checker);
        _ = (await inner.Workflows.Create(Id, Slug, SampleGraph(), "owner", Token)).Value;
        await using var chain = new ChainHarness(
            register: (services, h) => services
                .AddSingleton<IWorkflowStore>(inner.Workflows)
                .AddSingleton<IWorkflowChecker>(slow)
                .AddSingleton(new WorkflowChangeLog(h.Store, h.Held, h.Events, h.Callers))
                .AddScoped<IValidator<ApplyWorkflowOpsRequest>, AcceptAllValidator<ApplyWorkflowOpsRequest>>()
                .AddUngatedCommand<ApplyWorkflowOpsRequest, ApplyWorkflowOpsResponse, ApplyWorkflowOpsService>(),
            rows: WorkflowRows.All);
        _ = await chain.H.HoldLease();
        var edit = chain.Run<ApplyWorkflowOpsRequest, ApplyWorkflowOpsResponse>(new ApplyWorkflowOpsRequest(Slug, 1, Rename, "owner"), Human);

        await AssertGateFree(chain, slow);

        Assert.True((await edit.WaitAsync(TimeSpan.FromSeconds(10), TimeProvider.System, Token)).IsSuccess);
    }

    [Fact]
    public async Task A_command_does_not_wait_for_the_compile_behind_a_replace_that_compiles_slowly()
    {
        using var inner = new WorkflowWriteRig();
        var slow = new SlowChecker(inner.Checker);
        _ = (await inner.Workflows.Create(Id, Slug, SampleGraph(), "owner", Token)).Value;
        await using var chain = new ChainHarness(
            register: (services, h) => services
                .AddSingleton<IWorkflowStore>(inner.Workflows)
                .AddSingleton<IWorkflowChecker>(slow)
                .AddSingleton(new WorkflowChangeLog(h.Store, h.Held, h.Events, h.Callers))
                .AddScoped<IValidator<ReplaceWorkflowRequest>, AcceptAllValidator<ReplaceWorkflowRequest>>()
                .AddUngatedCommand<ReplaceWorkflowRequest, ReplaceWorkflowResponse, ReplaceWorkflowService>(),
            rows: WorkflowRows.All);
        _ = await chain.H.HoldLease();
        var replace = chain.Run<ReplaceWorkflowRequest, ReplaceWorkflowResponse>(new ReplaceWorkflowRequest(Slug, 1, GraphJson.Write(SampleGraph()), "owner"), Human);

        await AssertGateFree(chain, slow);

        Assert.True((await replace.WaitAsync(TimeSpan.FromSeconds(10), TimeProvider.System, Token)).IsSuccess);
    }

    // The write is inside its compile; a second command must still get through the gate, then the compile is let go.
    private static async Task AssertGateFree(ChainHarness chain, SlowChecker slow)
    {
        await slow.Entered.Task.WaitAsync(TimeSpan.FromSeconds(10), TimeProvider.System, Token);
        try
        {
            var second = chain.Start(new FixtureCommand("accept"), Human);
            var first = await Task.WhenAny(second, Task.Delay(TimeSpan.FromSeconds(10), TimeProvider.System, Token));

            Assert.Same(second, first);   // it got through while the compile was still parked; a held gate never lets it end, so 10 s only costs time on a red
            Assert.True((await second).IsSuccess);
        }
        finally
        {
            slow.Release.SetResult();
        }
    }

    private sealed class SlowChecker(IWorkflowChecker real) : IWorkflowChecker
    {
        public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async ValueTask<GraphValidator> Validator(CancellationToken cancellationToken)
        {
            _ = Entered.TrySetResult();
            await Release.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
            return await real.Validator(cancellationToken).ConfigureAwait(false);
        }
    }
}
