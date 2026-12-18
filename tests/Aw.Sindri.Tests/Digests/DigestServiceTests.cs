using Aw.Kernel.Testing;
using Aw.Sindri.Core.Digests;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.NeedsYou;
using Aw.Sindri.Core.Profile;

namespace Aw.Sindri.Tests.Digests;

/// <summary>
/// The daily digest over days of recorded events (issue 5255): a quiet day, a failure that repeats, a recovery, both daylight-saving changes, days asleep, a restart on either side of the
/// delivery, quiet hours, and off. Each due time gives at most one digest, and nothing that needs the owner waits for one.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class DigestServiceTests
{
    private const string LosAngeles = "America/Los_Angeles";

    private static readonly DigestSettings _on = new(Enabled: true, "UTC", "09:00");

    [Fact]
    public async Task Off_writes_nothing_and_reads_as_idle()
    {
        var rig = new DigestRig("2026-06-01T08:00:00Z", settings: null);
        await rig.Sync(ServiceOutcome.Failed);
        var before = rig.V.Slice.Store.Events.Count;

        var pass = await rig.Pass("2026-06-02T09:00:00Z");
        rig.Set(_on with { Enabled = false });
        _ = await rig.Pass("2026-06-03T09:00:00Z");

        Assert.True(pass.Value.Idle);
        Assert.Equal(before, rig.V.Slice.Store.Events.Count);
    }

    [Fact]
    public async Task A_quiet_day_delivers_nothing()
    {
        var rig = await Started(_on);
        await rig.Sync(ServiceOutcome.Ok);
        await rig.Nightly(occurrence: 1, ok: true);

        await rig.Passes("2026-06-01T08:10:00Z", "2026-06-02T12:00:00Z");

        Assert.Empty(rig.Delivered());
        Assert.Equal([At("2026-06-01T08:00:00Z"), At("2026-06-01T09:00:00Z"), At("2026-06-02T09:00:00Z")], rig.Records(EventTypes.DigestMarked).Select(static r => r.Due));
    }

    [Fact]
    public async Task A_repeated_failure_is_one_line_a_day_with_its_count_and_its_row_is_up_at_once()
    {
        var rig = await Started(_on);
        await rig.Sync(ServiceOutcome.Failed);
        Assert.Equal(NeedsYouKind.Failure, Assert.Single(await rig.NeedsYou()).Kind);   // before any digest
        await rig.Sync(ServiceOutcome.Failed);
        await rig.Sync(ServiceOutcome.Failed);
        await rig.Passes("2026-06-01T08:10:00Z", "2026-06-01T20:00:00Z");
        await rig.Sync(ServiceOutcome.Failed);
        await rig.Passes("2026-06-01T20:10:00Z", "2026-06-02T20:00:00Z");

        var delivered = rig.Delivered();

        Assert.Equal([3, 1], delivered.Select(static r => Assert.Single(Only(r).Failures).Failures));
        Assert.Equal([true, false], delivered.Select(static r => Only(r).Failures[0].New));
        Assert.Equal("service/index-sync", Only(delivered[0]).Failures[0].Route);
    }

    [Fact]
    public async Task A_recovery_is_delivered_once()
    {
        var rig = await Started(_on);
        await rig.Nightly(occurrence: 1, ok: false);
        await rig.Passes("2026-06-01T08:10:00Z", "2026-06-01T20:00:00Z");
        await rig.Nightly(occurrence: 2, ok: true);
        await rig.Passes("2026-06-01T20:10:00Z", "2026-06-04T20:00:00Z");

        var delivered = rig.Delivered();

        Assert.Equal(2, delivered.Count);
        _ = Assert.Single(Only(delivered[0]).Failures);
        Assert.Equal("workflow:nightly", Assert.Single(Only(delivered[1]).Recoveries).Key);
        Assert.Empty(Only(delivered[1]).Failures);
    }

    [Fact]
    public async Task A_cards_failed_run_stays_listed_when_another_cards_run_succeeds()
    {
        var rig = await Started(_on);
        await rig.Card(1, ok: false);
        await rig.Card(2, ok: true);
        await rig.Passes("2026-06-01T08:10:00Z", "2026-06-01T20:00:00Z");
        await rig.Card(3, ok: true);
        await rig.Ask("need:a", "web");
        await rig.Passes("2026-06-01T20:10:00Z", "2026-06-02T20:00:00Z");

        var delivered = rig.Delivered();

        Assert.Equal(2, delivered.Count);
        Assert.All(delivered, static r =>
        {
            Assert.Equal("workflow-run/board-pipeline@1:1", Assert.Single(r.Digest!.Groups.SelectMany(static g => g.Failures)).Route);
            Assert.Empty(r.Digest.Groups.SelectMany(static g => g.Recoveries));
        });
    }

    [Fact]
    public async Task Two_cards_that_failed_are_two_lines_with_their_own_links()
    {
        var rig = await Started(_on);
        await rig.Card(1, ok: false);
        await rig.Card(2, ok: false);

        _ = await rig.Pass("2026-06-01T09:00:00Z");

        Assert.Equal(["workflow-run/board-pipeline@1:1", "workflow-run/board-pipeline@1:2"], Only(Assert.Single(rig.Delivered())).Failures.Select(static f => f.Route), StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_failed_run_with_no_record_of_what_started_it_stays_listed()
    {
        var rig = await Started(_on);
        await rig.Card(1, ok: false, trigger: null);
        await rig.Card(2, ok: true, trigger: null);

        _ = await rig.Pass("2026-06-01T09:00:00Z");

        var digest = Only(Assert.Single(rig.Delivered()));
        Assert.Equal("sindri:run-failed:board-pipeline@1:1", Assert.Single(digest.Failures).Key);
        Assert.Empty(digest.Recoveries);
    }

    [Fact]
    public async Task A_failed_test_run_is_not_a_failure()
    {
        var rig = await Started(_on);
        await rig.Nightly(occurrence: 1_000_000_000, ok: false, WorkflowRunMode.Test);

        await rig.Passes("2026-06-01T08:10:00Z", "2026-06-01T12:00:00Z");

        Assert.Empty(rig.Delivered());
    }

    [Fact]
    public async Task The_spring_change_gives_one_digest_for_a_time_that_does_not_exist()
    {
        var rig = new DigestRig("2026-03-07T20:00:00Z", new DigestSettings(Enabled: true, LosAngeles, "02:30"));
        _ = await rig.Pass("2026-03-07T20:00:00Z");
        await rig.Ask("need:a", "web");

        await rig.Passes("2026-03-07T20:10:00Z", "2026-03-08T20:00:00Z");

        Assert.Equal(At("2026-03-08T10:00:00Z"), Assert.Single(rig.Delivered()).Due);
        _ = Assert.Single(rig.Records(EventTypes.DigestMarked));   // the one made when it was turned on
    }

    [Fact]
    public async Task The_autumn_change_gives_one_digest_for_a_time_that_comes_twice()
    {
        var rig = new DigestRig("2026-10-31T20:00:00Z", new DigestSettings(Enabled: true, LosAngeles, "01:30"));
        _ = await rig.Pass("2026-10-31T20:00:00Z");
        await rig.Sync(ServiceOutcome.Failed);
        await rig.Passes("2026-10-31T20:10:00Z", "2026-11-01T08:50:00Z");
        await rig.Sync(ServiceOutcome.Failed);

        await rig.Passes("2026-11-01T09:00:00Z", "2026-11-01T20:00:00Z");   // 01:30 comes again at 09:30Z

        Assert.Equal(At("2026-11-01T08:30:00Z"), Assert.Single(rig.Delivered()).Due);
    }

    [Fact]
    public async Task Days_asleep_give_one_digest_that_covers_all_of_them()
    {
        var rig = await Started(_on);
        await rig.Nightly(occurrence: 1, ok: false);
        _ = await rig.Pass("2026-06-01T09:00:00Z");
        await rig.Sync(ServiceOutcome.Failed);
        await rig.Ask("need:a", "web");
        rig.Restart();

        _ = await rig.Pass("2026-06-06T14:20:00Z");
        _ = await rig.Pass("2026-06-06T14:21:00Z");

        var delivered = rig.Delivered();
        Assert.Equal(2, delivered.Count);
        var catchUp = delivered[1];
        Assert.Equal((At("2026-06-06T09:00:00Z"), At("2026-06-01T09:00:00Z")), (catchUp.Due, catchUp.Since));
        Assert.Equal(["web", null], catchUp.Digest!.Groups.Select(static g => g.Project), StringComparer.Ordinal);
        Assert.Equal(2, catchUp.Digest.Groups[1].Failures.Count);   // the workflow's old one and the service's new one
    }

    [Fact]
    public async Task A_restart_before_the_record_delivers_it_once_and_after_it_delivers_nothing()
    {
        var rig = await Started(_on);
        await rig.Ask("need:a", "web");
        rig.Restart(new AppendFailingLedger(rig.V.Slice.Store));
        var lost = await rig.Pass("2026-06-01T09:00:00Z");

        rig.Restart();
        _ = await rig.Pass("2026-06-01T09:01:00Z");
        rig.Restart();
        _ = await rig.Pass("2026-06-01T09:02:00Z");

        Assert.True(lost.IsError);
        var delivered = Assert.Single(rig.Delivered());
        Assert.Equal((At("2026-06-01T09:00:00Z"), At("2026-06-01T09:01:00Z")), (delivered.Due, delivered.At));
        Assert.Equal("need:a", Assert.Single(Only(delivered).Decisions).Key);
    }

    [Fact]
    public async Task Quiet_hours_hold_the_digest_and_not_the_failure()
    {
        var rig = await Started(_on with { At = "23:00", QuietHours = "22:00-07:00" });
        _ = await rig.Pass("2026-06-01T23:30:00Z");
        await rig.Sync(ServiceOutcome.Failed);

        Assert.Equal(NeedsYouKind.Failure, Assert.Single(await rig.NeedsYou()).Kind);
        Assert.Empty(rig.Delivered());

        _ = await rig.Pass("2026-06-02T07:00:00Z");

        Assert.Equal(At("2026-06-01T23:00:00Z"), Assert.Single(rig.Delivered()).Due);
    }

    [Fact]
    public async Task A_stalled_view_waits_and_delivers_when_it_is_whole()
    {
        var rig = await Started(_on);
        await rig.Ask("need:a", "web");
        rig.V.Publish(stalledAt: 99);

        var waiting = await rig.Pass("2026-06-01T09:00:00Z");

        Assert.True(waiting.Value.Idle);
        Assert.Empty(rig.Delivered());

        rig.V.Publish(stalledAt: null);
        _ = await rig.Pass("2026-06-01T09:05:00Z");

        _ = Assert.Single(rig.Delivered());
    }

    [Fact]
    public async Task Turning_it_off_keeps_what_was_delivered()
    {
        var rig = await Started(_on);
        await rig.Ask("need:a", "web");
        _ = await rig.Pass("2026-06-01T09:00:00Z");

        rig.Set(settings: null);
        _ = await rig.Pass("2026-06-02T09:00:00Z");

        _ = Assert.Single(rig.Delivered());
    }

    // The digest turned on at 08:00 on June 1.
    private static async Task<DigestRig> Started(DigestSettings settings)
    {
        var rig = new DigestRig("2026-06-01T08:00:00Z", settings);
        _ = await rig.Pass("2026-06-01T08:00:00Z");
        return rig;
    }

    private static DateTimeOffset At(string text) => DigestRig.At(text);

    private static DigestGroup Only(DigestRecord record) => Assert.Single(record.Digest!.Groups);
}
