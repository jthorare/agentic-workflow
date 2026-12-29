using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Features.ListSessions;
using Aw.Sindri.Features.Sessions;
using Aw.Sindri.Host.Server;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.ListSessions;
using Aw.Sindri.Tests.Server;
using Aw.Sindri.Tests.Views;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Sindri.Tests.Sessions;

/// <summary>What the session list answers while no scan has succeeded since the start (issue 6113): never an empty list, and not "not read yet" for ever.</summary>
public sealed class CollectorFirstScanTests
{
    private static readonly TimeSpan _budget = TimeSpan.FromSeconds(1);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static async Task<Result<SessionList>> List(CollectorHarness c)
    {
        var rig = new SessionsRig();
        using var human = rig.Human();
        var service = new ListSessionsService(c.Snapshot, rig.Catalog, rig.Checkouts, rig.Base.Callers, new LaunchFacts(rig.LaunchViews, rig.Sandboxes, rig.Launches.Views, new PassThroughScrubber(), rig.Files), new ListSessionsBoardScope(new ViewsHarness().Views));
        return await service.Handle(new ListSessionsRequest(), Token);
    }

    // what a terminal is told: 016 closes it for good, 020 lets it ask again
    private static async Task<string> Pane(CollectorHarness c)
    {
        var locator = new SnapshotTerminalPaneLocator(c.Snapshot, new TmuxHostOptions());
        var found = await locator.Find(new SessionRef(AgentId.From("claude-code"), SessionId.From("owners")), Token);
        return found.Match(static _ => string.Empty, static error => error.Code);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_first_scan_that_overruns_is_still_not_read_yet()
    {
        var fake = new FakeProcessTable();
        using var table = new StuckTable(fake);
        var c = new CollectorHarness(processes: table);
        table.BlockReads = true;
        var first = c.Pass(_budget);
        await table.Tables.Reached(1);
        c.Base.Clock.Advance(_budget);
        Assert.True((await first).Overran);

        var list = await List(c);
        var pane = await Pane(c);
        table.Release();

        Assert.Equal(("SND-SESSION-002", "the agent list is not read yet"), (list.Error.Code, list.Error.Message));
        Assert.Equal("SND-AGENT-020", pane);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_first_scan_that_cannot_see_says_why()
    {
        var c = new CollectorHarness();
        c.Fake.Fail();

        _ = await c.Pass();

        Assert.Equal("proc-unreadable", (await List(c)).Error.Message);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_history_that_never_restores_is_named_after_some_tries()
    {
        var c = new CollectorHarness();
        _ = await c.Base.HoldLease();
        await using var provider = new ServiceCollection()
            .AddSingleton<ILedgerStore>(c.Base.Store)
            .AddSingleton<IService<RestoreFleetHistoryRequest, RestoreFleetHistoryResponse>>(new NeverRestores())
            .BuildServiceProvider();
        var clock = new SteppedClock(c.Base.Clock);
        using var host = new SessionCollectorHost(provider.GetRequiredService<IServiceScopeFactory>(), c.Base.Held, c.Base.Callers, c.Settings, c.Snapshot, clock, new ListLogger<SessionCollectorHost>());
        await host.StartAsync(Token);
        await clock.Armed();
        for (var i = 0; i < 6; i++)
        {
            await clock.Step(TimeSpan.FromSeconds(2));
            await clock.Armed();
        }

        await host.StopAsync(Token);

        Assert.Equal("SND-SESSION-001", (await List(c)).Error.Code);
        Assert.Equal("SND-AGENT-020", await Pane(c));
    }

    // why: the fault after some tries is the first row's text, and launcher.json's row says nothing about the scan
    [Fact, Trait("Lane", "unit")]
    public async Task The_scans_fault_stands_before_the_rows_every_pass_carries()
    {
        var fake = new FakeProcessTable();
        using var table = new StuckTable(fake);
        var c = new CollectorHarness(SessionSettings.Defaults with { TestOverride = true }, processes: table);
        table.BlockReads = true;
        var first = c.Pass(_budget);
        await table.Tables.Reached(1);
        c.Base.Clock.Advance(_budget);
        _ = await first;
        table.Release();

        Assert.Equal(["SND-SESSION-001", "SND-SESSION-003"], c.Snapshot.Current!.Problems.Select(static p => p.Code), StringComparer.Ordinal);
    }

    private sealed class NeverRestores : IService<RestoreFleetHistoryRequest, RestoreFleetHistoryResponse>
    {
        public ValueTask<Result<RestoreFleetHistoryResponse>> Handle(RestoreFleetHistoryRequest request, CancellationToken cancellationToken) =>
            new(Core.SindriErrors.ServiceFailed.With("the ledger can't be read"));
    }
}
