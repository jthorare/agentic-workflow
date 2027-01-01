using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Remote;
using Aw.Sindri.Features.ListWorkshopRuns;
using Aw.Sindri.Features.StopWorkshop;
using Aw.Sindri.Host.Server;
using Aw.Sindri.Testing;
using Microsoft.Extensions.Logging.Abstractions;

namespace Aw.Sindri.Tests.Workshop;

/// <summary>Issue 7047: a person starts and stops an app, an agent session reads its state, and Sindri itself ends the apps when it stops.</summary>
[Lane(TestLane.Integration)]
public sealed class WorkshopRunCallersTests
{
    private static readonly CallerContext _session = new CallerContextBuilder().Session().InRepo("demo").Build();

    [Fact]
    public async Task An_agent_session_starts_no_app_even_when_its_steps_are_approved()
    {
        using var rig = await WorkshopRig.Create();
        _ = (await rig.Approve((await rig.Get()).Value.Hash)).Value;
        var runner = new WorkshopStartsTests.SeenRunner();

        Assert.Equal(SindriErrors.AuthRefused.Code, (await rig.StartAs(_session, runner)).Error.Code);
        Assert.Null(runner.Started);
        Assert.True((await rig.StartAs(WorkshopRig.Human(), runner)).IsSuccess);
    }

    [Fact]
    public async Task An_agent_session_reads_the_runs_and_stops_none()
    {
        var runner = new WorkshopStartsTests.SeenRunner();
        var callers = new FixedCallerContextAccessor(_session);
        var ct = TestContext.Current.CancellationToken;

        Assert.True((await new ListWorkshopRunsService(callers, runner).Handle(new ListWorkshopRunsRequest(), ct)).IsSuccess);
        Assert.Equal(SindriErrors.AuthRefused.Code, (await new StopWorkshopService(callers, runner).Handle(new StopWorkshopRequest(new string('a', 32)), ct)).Error.Code);
        Assert.Empty(runner.Calls);
    }

    [Theory]
    [InlineData("session")]
    [InlineData("mate")]
    [InlineData("phone")]
    public async Task Only_the_owner_in_person_starts_and_stops(string who)
    {
        using var rig = await WorkshopRig.Create();
        _ = (await rig.Approve((await rig.Get()).Value.Hash)).Value;
        var builder = new CallerContextBuilder().InRepo("demo");
        var caller = who switch
        {
            "session" => builder.Session().Build(),
            "mate" => builder.Mate().Build(),
            _ => CallerContext.Remote(DeviceId.From("dev_" + new string('1', 32)), new SequentialIdGenerator()),
        };
        var runner = new WorkshopStartsTests.SeenRunner();

        var start = await rig.StartAs(caller, runner);
        var stop = await new StopWorkshopService(new FixedCallerContextAccessor(caller), runner).Handle(new StopWorkshopRequest(new string('a', 32)), TestContext.Current.CancellationToken);

        Assert.Equal((SindriErrors.AuthRefused.Code, SindriErrors.AuthRefused.Code), (start.Error.Code, stop.Error.Code));
        Assert.Null(runner.Started);
        Assert.Empty(runner.Calls);
    }

    [Fact]
    public async Task A_stop_of_a_name_that_is_no_run_is_unknown()
    {
        var runner = new WorkshopStartsTests.SeenRunner();

        Assert.Equal(SindriErrors.WorkshopRunUnknown.Code, (await new StopWorkshopService(new FixedCallerContextAccessor(WorkshopRig.Human()), runner).Handle(new StopWorkshopRequest("web"), TestContext.Current.CancellationToken)).Error.Code);
        Assert.Empty(runner.Calls);
    }

    [Fact]
    public async Task Sindri_ends_what_a_crash_left_when_it_starts_and_the_open_runs_when_it_stops()
    {
        var runner = new WorkshopStartsTests.SeenRunner();
        var host = new WorkshopHost(runner, NullLogger<WorkshopHost>.Instance);

        await host.StartAsync(TestContext.Current.CancellationToken);
        Assert.Equal(["recover"], runner.Calls);

        await host.StopAsync(TestContext.Current.CancellationToken);
        Assert.Equal(["recover", "stop all"], runner.Calls);
    }
}
