using System.Globalization;
using System.Text.Json;
using Aw.Context.Core.Records;
using Aw.Context.Core.Sources;
using Aw.Context.Testing.Records;
using Aw.Kernel;
using Aw.Kernel.Json;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Scheduling;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Core.Worktrees;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.Views;
using Aw.Sindri.Tests.Workflow.Blocks.Input;
using Microsoft.Extensions.Logging.Abstractions;

namespace Aw.Sindri.Tests.Boards;

/// <summary>
/// The real 'board-pr-sweep' service and the real tracking over an in-memory ledger, views and record store (issue 5328). The GitHub source lists 'Acme/api'; the checkout given to the rig
/// has it as its origin. No method writes a 'worktree.*' or 'board.*' event: those come from the code under test, and <see cref="CatchUp"/> folds them as the projector does.
/// </summary>
internal sealed class TrackingRig
{
    private const string Context = """{"sources":{"github":{"repos":["Acme/api"]}}}""";

    private readonly ViewsHarness _v = new();
    private readonly FakeRecordStore _records = new();
    private readonly IWorktreeRegistry _registry;
    private readonly FakeRepoScanTree _origins = new();
    private LeaseGrant? _grant;
    private long _folded;

    private TrackingRig(string checkout, IWorktreeRegistry registry)
    {
        _registry = registry;
        _ = _origins.Checkout(checkout, "git@github.com:Acme/api.git");
        Tracking = new WorktreeTracking(new WorktreeEvents(Slice.Store, Slice.Events), Slice.Held, _v.Origins(_origins), _v.Views, NullLogger<WorktreeTracking>.Instance);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    internal SliceHarness Slice => _v.Slice;

    /// <summary>What create, remove and sweep call.</summary>
    internal IWorktreeTracking Tracking { get; }

    internal static async Task<TrackingRig> Start(string checkout, IWorktreeRegistry registry, bool lease = true)
    {
        var rig = new TrackingRig(checkout, registry);
        var profile = ProfileRules.Check(new SindriProfile(1, "thor", Repos: [new RepoEntry("api", "/repos/api")], Context: JsonDocument.Parse(Context).RootElement.Clone())).Value;
        rig.Slice.Profiles.Live = new LoadedProfile(profile, ProfileHashing.Of(AwJson.Serialize(profile, SliceHarness.Json)), "/home/profile.yaml");
        if (lease)
        {
            await rig.Hold();
        }

        return rig;
    }

    internal async Task Hold() => _grant = await Slice.HoldLease();

    /// <summary>Stores a PR record the way a sync does.</summary>
    internal async Task Stored(int number, RecordState state, string? headRepo = "Acme/api", string headRef = "feat/x")
    {
        var version = string.Create(CultureInfo.InvariantCulture, $"{state}-{Slice.Clock.GetUtcNow().UtcTicks}");
        var record = RecordSamples.Record(string.Create(CultureInfo.InvariantCulture, $"github:pr/Acme/api/{number}"), version, RecordSamples.Github) with
        {
            Kind = RecordKind.Pr,
            State = state,
            Audience = AudienceKey.From("repo:Acme/api"),
            Pull = new PullFacts([], "abc", [], Mergeable: true, headRef, headRepo),
        };
        Assert.True((await _records.Commit(RecordSamples.Batch(RecordSamples.Github, 1, RecordSamples.Write(record, "body")), Ct)).IsSuccess);
    }

    /// <summary>One run of the service five minutes after the last, then the projector's fold of what it wrote.</summary>
    internal async Task<ScheduledResult> Tick()
    {
        Slice.Clock.Advance(TimeSpan.FromMinutes(5));
        var result = await Run();
        await CatchUp();
        return result;
    }

    /// <summary>One run with nothing folded after it.</summary>
    internal async Task<ScheduledResult> Run()
    {
        var result = await Run(revertsFail: null);
        Assert.True(result.IsSuccess, result.IsError ? result.Error.Message : null);
        return result.Value;
    }

    /// <summary>One run whose revert watch fails with the error given, or sees no open PR when it is null; nothing is folded after it.</summary>
    internal async Task<Result<ScheduledResult>> Run(Error? revertsFail)
    {
        var index = new ContextOpenPrIndex(Slice.Profiles, EngineProxy.Of(new StoreContext(_records)));
        var reverts = revertsFail is null ? BoardSweepParts.NoReverts(index, _v.Views) : BoardSweepParts.FailingReverts(revertsFail, index, _v.Views);
        var service = new BoardPrSweepService(_v.Views, index, Slice.Store, Slice.Events, reverts, _v.Watch(index, _registry, _origins), BoardSweepParts.NoHandsOff(_v.Views));
        return await service.Run(new ScheduledRun(_grant!, Slice.Clock.GetUtcNow()), Ct);   // why: a test that runs the service holds the lease
    }

    /// <summary>Folds the ledger events the views don't have yet.</summary>
    internal async Task CatchUp()
    {
        var page = Slice.Store.Events.Where(e => e.Sequence > _folded).ToList();
        if (page.Count > 0)
        {
            await _v.Apply(page);
            _folded = page[^1].Sequence;
        }
    }

    /// <summary>Publishes the views as stalled, as the projector does on an event it can't fold.</summary>
    internal void Stall() => _v.Publish(_folded + 1);

    internal async Task<IReadOnlyList<WorktreeRow>> Rows() => (await _v.Views.List<WorktreeRow>(ViewNames.Worktrees, Ct)).Value;

    /// <summary>The recorded event types, in order.</summary>
    internal IReadOnlyList<string> Types() => [.. Slice.Store.Events.Select(static e => e.Envelope.Type)];
}
