using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Digests;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Features.GetDigest;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Digests;

/// <summary>GET /sindri/digest (issue 5255): the newest delivered digest and the next due time, off and on, and what a session may see of it.</summary>
[Lane(TestLane.Unit)]
public sealed class GetDigestServiceTests
{
    private readonly DigestRig _rig = new("2026-06-01T08:00:00Z", new DigestSettings(Enabled: true, "UTC", "09:00"));

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task On_and_nothing_delivered_names_the_next_due_time()
    {
        var read = (await AsOwner()).Value;

        Assert.Equal(new GetDigestResponse(Enabled: true, "UTC", DigestRig.At("2026-06-01T09:00:00Z"), Latest: null), read);
    }

    [Fact]
    public async Task Never_turned_on_reads_as_off()
    {
        _rig.Set(settings: null);

        Assert.Equal(new GetDigestResponse(Enabled: false, Timezone: null, NextDue: null, Latest: null), (await AsOwner()).Value);
    }

    [Fact]
    public async Task The_newest_digest_stays_readable_past_a_quiet_day_and_after_it_is_turned_off()
    {
        await Deliver(Group("web", Entry("a", repo: null)));
        await _rig.Record(EventTypes.DigestMarked, Record(digest: null) with { Due = DigestRig.At("2026-06-02T09:00:00Z") });
        _rig.Set(settings: null);

        var read = (await AsOwner()).Value;

        Assert.False(read.Enabled);
        Assert.Equal(DigestRig.At("2026-06-01T09:00:00Z"), read.Latest!.Due);
        Assert.Equal("a", Assert.Single(Assert.Single(read.Latest.Groups).Decisions).Key);
    }

    [Fact]
    public async Task A_session_reads_its_own_repos_lines_and_the_count_of_the_rest()
    {
        await Deliver(Group("web", Entry("a", "demo"), Entry("b", "other")), Group(project: null, Entry("c", repo: null)));
        using var session = _rig.V.Slice.Callers.Enter(A.Caller().Session().InRepo("demo").Build());

        var latest = (await Service().Handle(new GetDigestRequest(), Token)).Value.Latest!;

        Assert.Equal("a", Assert.Single(Assert.Single(latest.Groups).Decisions).Key);
        Assert.Equal(2, latest.Omitted);
    }

    [Fact]
    public async Task A_read_with_no_caller_is_refused() =>
        Assert.Equal(SindriErrors.AuthRefused.Code, (await Service().Handle(new GetDigestRequest(), Token)).Error.Code);

    private async Task<Result<GetDigestResponse>> AsOwner()
    {
        using var owner = _rig.V.Slice.Callers.Enter(A.Caller().Human().Build());
        return await Service().Handle(new GetDigestRequest(), Token);
    }

    private Task Deliver(params DigestGroup[] groups) => _rig.Record(EventTypes.DigestDelivered, Record(new DailyDigest(groups)));

    private static DigestRecord Record(DailyDigest? digest) =>
        new(DigestRig.At("2026-06-01T09:00:00Z"), DigestRig.At("2026-06-01T09:00:30Z"), DigestRig.At("2026-05-31T09:00:00Z"), 1, "UTC", [], [], [], digest);

    private static DigestGroup Group(string? project, params DigestEntry[] decisions) => new(project, decisions, [], []);

    private static DigestEntry Entry(string id, string? repo) =>
        new(id, "Which one?", repo is null ? null : RepoName.From(repo), DigestRig.At("2026-05-31T12:00:00Z"), "home/needs-you", New: true);

    private GetDigestService Service() => new(_rig.V.Slice.Profiles, _rig.V.Slice.Store, _rig.V.Slice.Events, _rig.V.Slice.Callers, _rig.V.Slice.Clock);
}
