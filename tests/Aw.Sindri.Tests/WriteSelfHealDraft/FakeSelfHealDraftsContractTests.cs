using Aw.Kernel.Testing;
using Aw.Sindri.Core.Health;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.WriteSelfHealDraft;

[Lane(TestLane.Unit)]
public sealed class FakeSelfHealDraftsContractTests : SelfHealDraftsContract
{
    private readonly FakeSelfHealDrafts _fake = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    protected override ISelfHealDrafts Drafts => _fake;

    protected override string? Read(string name) => _fake.Drafts.GetValueOrDefault(name);

    protected override void Later() => _fake.Now += TimeSpan.FromMinutes(1);

    [Fact]
    public async Task The_newest_time_is_the_latest_write()
    {
        _fake.Now = DateTimeOffset.UnixEpoch.AddHours(2);
        _ = await _fake.Save(DraftA, "one\n", Ct);
        _fake.Now = DateTimeOffset.UnixEpoch.AddHours(1);
        _ = await _fake.Save(DraftB, "two\n", Ct);

        var status = await _fake.Status(Ct);

        Assert.Equal(DateTimeOffset.UnixEpoch.AddHours(2), status.NewestAt);
    }

    [Fact]
    public async Task An_unreadable_folder_says_so_and_counts_nothing()
    {
        _ = await _fake.Save(DraftA, "one\n", Ct);
        _fake.Unreadable = true;

        var status = await _fake.Status(Ct);

        Assert.Equal((0, null, true), (status.Count, status.NewestAt, status.Unreadable));
    }
}
