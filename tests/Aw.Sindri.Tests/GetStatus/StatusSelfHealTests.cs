using Aw.Sindri.Core.Health;
using Aw.Sindri.Features.GetStatus;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.Views;

namespace Aw.Sindri.Tests.GetStatus;

/// <summary>
/// GET /status says what the self-heal drafts folder holds (#5152): the count, the newest draft's time and the folder while a draft is there, a folder
/// that can't be listed as such, and nothing at all while there is no draft. A draft never changes the health word.
/// </summary>
public sealed class StatusSelfHealTests
{
    private static readonly string _draftA = new string('a', 64) + ".md";
    private static readonly string _draftB = new string('b', 64) + ".md";

    private readonly ViewsHarness _v = new();
    private readonly FakeSelfHealDrafts _drafts = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task<GetStatusResponse> Status(bool withDrafts = true)
    {
        _v.Slice.Profiles.Live = SliceHarness.Profile("5s");
        _ = await _v.Slice.HoldLease();
        _v.Publish(stalledAt: null);
        var side = withDrafts ? new StatusSideReads(selfHeal: _drafts) : null;
        var service = new GetStatusService(_v.Slice.Held, new ProfileReads(_v.Slice.Profiles, _v.Slice.Profiles), _v.Slice.Store, _v.Progress, new HealthServiceRows(_v.Views, []), new InMemorySessionSnapshot(), side);
        return (await service.Handle(new GetStatusRequest(), Ct)).Value;
    }

    [Fact, Trait("Lane", "unit")]
    public async Task No_draft_leaves_the_field_out()
    {
        var status = await Status();

        Assert.Null(status.SelfHeal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_host_with_no_drafts_folder_leaves_the_field_out()
    {
        var status = await Status(withDrafts: false);

        Assert.Null(status.SelfHeal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Drafts_are_counted_with_the_newest_ones_time_and_the_folder()
    {
        _drafts.Now = DateTimeOffset.UnixEpoch.AddHours(1);
        _ = await _drafts.Save(_draftA, "one\n", Ct);
        _drafts.Now = DateTimeOffset.UnixEpoch.AddHours(5);
        _ = await _drafts.Save(_draftB, "two\n", Ct);

        var status = await Status();

        Assert.Equal(new SelfHealDraftsStatus(2, DateTimeOffset.UnixEpoch.AddHours(5), FakeSelfHealDrafts.Folder), status.SelfHeal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Only_files_that_are_not_drafts_leave_the_field_out()
    {
        _ = await _drafts.Save("notes.md", "mine\n", Ct);
        _ = await _drafts.Save(_draftA + ".tmp-4242", "half\n", Ct);

        var status = await Status();

        Assert.Null(status.SelfHeal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_folder_that_cannot_be_listed_is_served_as_unreadable()
    {
        _drafts.Unreadable = true;

        var status = await Status();

        Assert.Equal(new SelfHealDraftsStatus(0, NewestAt: null, FakeSelfHealDrafts.Folder, Unreadable: true), status.SelfHeal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_draft_does_not_change_the_health_word()
    {
        _ = await _drafts.Save(_draftA, "one\n", Ct);

        var status = await Status();

        Assert.Equal(HealthWord.Healthy, status.Health!.Word);
        Assert.Empty(status.Health.Problems);
    }
}
