using Aw.CodeIndex.Core;
using Aw.CodeIndex.Testing;
using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Doctor;
using Aw.Sindri.Core.Jobs;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Scheduling;
using Aw.Sindri.Features.CodeIndexJobs;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.Server;
using Microsoft.Extensions.Logging.Abstractions;

namespace Aw.Sindri.Tests.CodeIndexJobs;

/// <summary>'index.code.enabled: false' (#6561): no build and no embedding starts, from a tick, a run by hand or a job whose turn comes; a tick is quiet and a hand is told the key.</summary>
public sealed class CodeIndexOffTests
{
    private readonly CodeIndexJobsRig _rig = new();
    private Core.Lease.LeaseGrant? _grant;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task ApproveOff() => await _rig.Approve(Ct, new IndexSettings(Code: new CodeSettings(Enabled: false)));

    private async Task<Result<ScheduledResult>> Run(IScheduledService service, bool manual)
    {
        var grant = _grant ??= await _rig.Harness.HoldLease();
        using var caller = _rig.Harness.Callers.EnterService(service.Identity().Value);
        return await service.Run(new ScheduledRun(grant, _rig.Harness.Clock.GetUtcNow()) { Manual = manual }, Ct);
    }

    private CodeIndexMainMoveService MainMove() =>
        new(_rig.Scopes, _rig.Index, _rig.Heads, _rig.Jobs, new Unreached<BuildCodeIndexRequest>(), new BuildPace(_rig.Harness.Clock), NullLogger<CodeIndexMainMoveService>.Instance);

    private CodeIndexEmbedService Embed() =>
        new(_rig.Scopes, _rig.Index, _rig.Jobs, new Unreached<EmbedCodeIndexRequest>(), _rig.Harness.Clock, NullLogger<CodeIndexEmbedService>.Instance);

    [Theory, Trait("Lane", "unit")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Neither_service_starts_a_job_and_only_a_run_by_hand_is_refused(bool embed)
    {
        await ApproveOff();
        _ = _rig.Heads.With(CodeIndexJobsRig.Demo, CodeIndexJobsRig.New, onDefaultBranch: true);
        _ = _rig.Index.WithIndex(CodeIndexJobsRig.Demo, CodeIndexJobsRig.Old);
        IScheduledService service = embed ? Embed() : MainMove();

        var tick = await Run(service, manual: false);
        var asked = await Run(service, manual: true);

        Assert.True(tick.Value.Idle);
        Assert.Contains("index.code.enabled", tick.Value.Summary, StringComparison.Ordinal);
        Assert.Equal(CodeIndexErrors.IndexOff.Code, asked.Error.Code);
        Assert.Contains("index.code.enabled", asked.Error.Message, StringComparison.Ordinal);
        Assert.Empty(_rig.Index.Swept);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_build_or_embed_job_whose_turn_comes_is_refused_and_the_index_is_not_touched()
    {
        await ApproveOff();
        var events = new CodeIndexEventSource(_rig.Harness.Held, _rig.Harness.Store, _rig.Harness.Events);
        var build = new BuildCodeIndexService(_rig.Scopes, _rig.Index, events, new FakeJobContextAccessor(), _rig.Heads);
        var embed = new EmbedCodeIndexService(_rig.Scopes, _rig.Index, _rig.Harness.Clock, new FakeJobContextAccessor());
        using var caller = _rig.Harness.Callers.EnterService("code-index-main-move");

        var built = await build.Handle(new BuildCodeIndexRequest("demo", CodeIndexJobsRig.New.Value), Ct);
        var embedded = await embed.Handle(new EmbedCodeIndexRequest("demo"), Ct);

        Assert.Equal((CodeIndexErrors.IndexOff.Code, CodeIndexErrors.IndexOff.Code), (built.Error.Code, embedded.Error.Code));
        Assert.Empty(_rig.Index.Builds);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_map_gate_waits_for_no_index()
    {
        await ApproveOff();
        var outlooks = new CodeIndexOutlooks(_rig.Scopes, _rig.Index, _rig.Heads, _rig.Jobs, new NoPauses(), _rig.Harness.Clock);
        var hold = new MapHoldState(3, CodeIndexJobsRig.Now, new Dictionary<string, MapRepoHead>(StringComparer.Ordinal) { ["demo"] = new(CodeIndexJobsRig.New.Value, OnDefaultBranch: true) });

        var read = await outlooks.Read(hold, Ct);

        Assert.True(await outlooks.Off(Ct));
        Assert.Equal(IndexOutlook.Absent, read.Value["demo"].Outlook);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Doctor_says_off_in_one_ok_row()
    {
        await ApproveOff();
        var doctor = new CodeIndexDoctor(_rig.Index, _rig.Heads, _rig.Jobs, new CodeIndexProbes(new FakeEmbedder(), new FakePins()), _rig.Harness.Clock, _rig.Harness.Profiles, new NoPauses());

        var row = Assert.Single(await doctor.Check((await _rig.Harness.Profiles.Latest(Ct)).Value, Ct));

        Assert.Equal(("code-index", CheckState.Ok), (row.Name, row.State));
        Assert.StartsWith("off (index.code.enabled: false)", row.Detail, StringComparison.Ordinal);
    }

    // Any call fails the test: off means the command chain is never asked to start a job.
    private sealed class Unreached<TRequest> : IService<TRequest, JobStartedResponse>
        where TRequest : notnull
    {
        public ValueTask<Result<JobStartedResponse>> Handle(TRequest request, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("a job was started with the code index off");
    }
}
