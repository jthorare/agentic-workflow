using Aw.Kernel.Testing;
using Aw.Sindri.Core.Home;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Home;

/// <summary>A done row returns only on activity addressed to the owner and newer than the moment it was marked done (home spec §5.4).</summary>
[Lane(TestLane.Unit)]
public sealed class HomeReviveTests
{
    private static readonly DateTimeOffset DoneAt = HomeRowSamples.Since.AddHours(1);

    private static HomeActivity Seen(HomeActivityKind kind, bool addressed = true, int hoursAfterDone = 1, string? sha = null) =>
        new(kind, DoneAt.AddHours(hoursAfterDone), addressed, sha);

    [Theory]
    [InlineData(HomeActivityKind.SessionAsking)]
    [InlineData(HomeActivityKind.CiRed)]
    [InlineData(HomeActivityKind.NewHead)]
    [InlineData(HomeActivityKind.ReviewRequested)]
    public void Revive_ignores_activity_not_addressed_to_owner(HomeActivityKind kind)
    {
        var decision = HomeRevive.Decide(DoneAt, doneHeadSha: "a1", Seen(kind, addressed: false, sha: "b2"));

        Assert.False(decision.Revive);
    }

    [Theory]
    [InlineData(HomeActivityKind.SessionAsking)]
    [InlineData(HomeActivityKind.CiRed)]
    [InlineData(HomeActivityKind.NewHead)]
    [InlineData(HomeActivityKind.ReviewRequested)]
    public void Revive_brings_a_done_row_back_on_each_trigger_addressed_to_the_owner_and_newer_than_done(HomeActivityKind kind)
    {
        var decision = HomeRevive.Decide(DoneAt, doneHeadSha: "a1", Seen(kind, sha: "b2"));

        Assert.True(decision.Revive);
    }

    [Theory]
    [InlineData(HomeActivityKind.SessionAsking, 0)]
    [InlineData(HomeActivityKind.CiRed, -2)]
    [InlineData(HomeActivityKind.ReviewRequested, -1)]
    public void Revive_ignores_activity_that_is_not_newer_than_done(HomeActivityKind kind, int hoursAfterDone)
    {
        var decision = HomeRevive.Decide(DoneAt, doneHeadSha: null, Seen(kind, hoursAfterDone: hoursAfterDone));

        Assert.False(decision.Revive);
    }

    [Fact]
    public void Revive_ignores_a_head_commit_that_is_the_one_the_row_was_done_on()
    {
        var decision = HomeRevive.Decide(DoneAt, doneHeadSha: "a1", Seen(HomeActivityKind.NewHead, sha: "a1"));

        Assert.False(decision.Revive);
    }

    [Fact]
    public void Revive_ignores_a_quiet_source()
    {
        var decision = HomeRevive.Decide(DoneAt, doneHeadSha: null, Seen(HomeActivityKind.None));

        Assert.False(decision.Revive);
    }

    [Fact]
    public void ActivityOf_reads_a_session_asking_row_as_addressed_when_it_waits_on_the_owner()
    {
        var row = HomeRowSamples.Row() with { Kind = HomeKind.AgentAsking, WaitsOn = "you" };

        var activity = HomeRevive.ActivityOf(row);

        Assert.Equal(HomeActivityKind.SessionAsking, activity.Kind);
        Assert.True(activity.AddressedToOwner);
        Assert.Equal(row.Since, activity.At);
    }

    [Fact]
    public void ActivityOf_reads_a_row_waiting_on_someone_else_as_not_addressed()
    {
        var row = HomeRowSamples.Row() with { WaitsOn = "sam" };

        Assert.False(HomeRevive.ActivityOf(row).AddressedToOwner);
    }
}
