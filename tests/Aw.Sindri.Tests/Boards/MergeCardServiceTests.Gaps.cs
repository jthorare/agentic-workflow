using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Remote;
using Aw.Sindri.Core.Reviews.Readiness;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Boards;

public sealed partial class MergeCardServiceTests
{
    [Theory]
    [InlineData("check-runs")]
    [InlineData("statuses")]
    public async Task Unread_checks_or_statuses_merge_nothing(string source)
    {
        var card = await Card(Green(1));
        _forge.Observations[Link(1)] = _forge.Observations[Link(1)] with
        {
            Complete = false,
            Gaps = [new ObservedPullGap("PageLimit", source, "cut short")],
        };

        var refused = await Press(card);

        Assert.Empty(_forge.Merges);
        Assert.Contains("could not read every check", refused.Error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_paired_device_is_refused_at_the_service()
    {
        var card = await Card(Green(1));
        using var entered = _rig.H.Boards.Slice.Callers.Enter(A.Caller().Human().Build() with
        {
            Class = CallerClass.RemoteHuman,
            RemoteDevice = DeviceId.From("dev_" + new string('1', 32)),
        });
        var service = new MergeCardService(_rig.H.Boards.Slice.Callers, _rig.H.Cards(), _rig.Gate, _forge, new InMemoryProfiles(), _rig.H.Boards.Slice.Clock, Look());

        var refused = await service.Handle(Shown(card), Token);

        Assert.Equal("SND-MERGE-001", refused.Error.Code);
        Assert.Empty(_forge.Calls);
    }

    [Theory]
    [InlineData(false, "conflict with its base branch")]
    [InlineData(null, "has not said yet")]
    public async Task Unmergeable_or_unknown_mergeability_merges_nothing(bool? mergeable, string expectedWords)
    {
        var pull = Green(1);
        pull.Mergeable = mergeable;
        var card = await Card(pull);

        var refused = await Press(card);

        Assert.Empty(_forge.Merges);
        Assert.Contains(expectedWords, refused.Error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_caller_that_goes_away_during_the_merge_still_records_it()
    {
        var card = await Card(Green(1));
        using var gone = CancellationTokenSource.CreateLinkedTokenSource(Token);
        _forge.OnMerge = gone.Cancel;
        using var entered = _rig.H.Boards.Slice.Callers.Enter(A.Caller().Human().Build());
        var service = new MergeCardService(_rig.H.Boards.Slice.Callers, _rig.H.Cards(), _rig.Gate, _forge, new InMemoryProfiles(), _rig.H.Boards.Slice.Clock, Look());

        var merged = await service.Handle(Shown(card), gone.Token);

        Assert.True(merged.IsSuccess, merged.IsError ? merged.Error.Message : null);
        Assert.Equal(1, _rig.H.Count(EventTypes.BoardCardMerged));
    }

    [Fact]
    public async Task A_push_that_lands_during_the_merge_call_refuses_and_records_nothing()
    {
        var pull = Green(1);
        var card = await Card(pull);
        _forge.OnMerge = () => pull.HeadSha = Pushed;

        var refused = await Press(card);

        Assert.Equal("SND-MERGE-002", refused.Error.Code);
        Assert.Equal(PullState.Open, pull.State);
        Assert.Equal(0, _rig.H.Count(EventTypes.BoardCardMerged));
    }
}
