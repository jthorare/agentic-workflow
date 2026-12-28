using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Remote;
using Aw.Sindri.Features.StartSession;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.Sessions;

namespace Aw.Sindri.Tests.StartSession;

/// <summary>A paired device may start an agent (issue 7039): the answer says nothing about tmux, and the ledger names the device.</summary>
public sealed class StartSessionPairedDeviceTests : IDisposable
{
    private static readonly DeviceId _device = DeviceId.From("dev_" + new string('1', 32));

    private readonly StartRig _r = new();

    public void Dispose() => _r.Dispose();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static StartSessionRequest Request() => new(RepoName.From("demo"), AgentId.From("claude-code"), "fix the flaky test", Worktree: false, ActId.From("k3j9x0a1"));

    private IDisposable AsPhone() => _r.Base.Callers.Enter(CallerContext.Remote(_device, new SequentialIdGenerator()));

    [Fact, Trait("Lane", "unit")]
    public async Task A_paired_device_starts_an_agent_and_is_told_nothing_about_tmux()
    {
        using var phone = AsPhone();
        var service = _r.Service();

        var started = await service.Handle(Request(), Token);
        var again = await service.Handle(Request(), Token);

        Assert.True(started.IsSuccess, started.IsError ? started.Error.ToString() : null);
        Assert.Equal(("sindri-k3j9x0a1", "starting"), (started.Value.Id.Value, started.Value.State));
        Assert.Null(started.Value.Host);
        Assert.Null(again.Value.Host);
        _ = Assert.Single(_r.Host.Started);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_ledger_names_the_device_as_the_one_that_started_it()
    {
        using var phone = AsPhone();

        _ = await _r.Service().Handle(Request(), Token);

        var recorded = Assert.Single(_r.Base.Store.Events, e => string.Equals(e.Envelope.Type, EventTypes.AgentOp, StringComparison.Ordinal));
        Assert.Equal("remote:" + _device.Value, recorded.Envelope.Actor);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_service_of_Sindri_is_still_refused()
    {
        using var service = _r.Base.Callers.Enter(A.Caller().Service("setup").Build());

        var refused = await _r.Service().Handle(Request(), Token);

        Assert.True(refused.IsError);
        Assert.Equal(SindriErrors.AuthRefused.Code, refused.Error.Code);
        Assert.Empty(_r.Host.Started);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_paired_device_is_told_of_a_gone_folder_without_its_path()
    {
        _r.Checks.Folders.Clear();
        using var phone = AsPhone();

        var refused = await _r.Service().Handle(Request(), Token);

        Assert.True(refused.IsError);
        Assert.Equal(SindriErrors.AgentRepoUnusable.Code, refused.Error.Code);
        Assert.Contains("demo", refused.Error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(StartRig.RepoPath, refused.Error.Message, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_paired_device_is_told_of_a_failed_worktree_without_gits_line()
    {
        _r.Worktrees.MakeFails = KernelErrors.Unavailable.With("fatal: '/work/demo/.wt' is already checked out");
        using var phone = AsPhone();

        var failed = await _r.Service().Handle(Request() with { Worktree = true }, Token);

        Assert.True(failed.IsError);
        Assert.Equal(SindriErrors.AgentStartFailed.Code, failed.Error.Code);
        Assert.DoesNotContain("/work/", failed.Error.Message, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_paired_device_is_told_of_a_missing_agent_without_its_path()
    {
        _r.Catalog = new AgentCatalog([SessionData.Claude with { Bin = "/work/tools/claude" }]);
        _r.Checks.Installed = false;
        using var phone = AsPhone();

        var refused = await _r.Service().Handle(Request(), Token);

        Assert.True(refused.IsError);
        Assert.Equal(SindriErrors.AgentNotReady.Code, refused.Error.Code);
        Assert.DoesNotContain("/work/", refused.Error.Message, StringComparison.Ordinal);
        Assert.Null(refused.Error.Extensions);
    }
}
