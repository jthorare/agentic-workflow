using Aw.Sindri.Core;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Reviews.Readiness;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Boards;

/// <summary>Open review threads, and what each answer of the forge is said as.</summary>
public sealed partial class MergeCardServiceTests
{
    [Theory]
    [InlineData(1, "1 review thread is not resolved; nothing was merged")]
    [InlineData(2, "2 review threads are not resolved; nothing was merged")]
    public async Task An_open_review_thread_merges_nothing_and_says_how_many(int open, string said)
    {
        var pull = Green(1);
        _forge.Observations[Link(1)] = _forge.Observations[Link(1)] with { UnresolvedThreads = [.. Enumerable.Range(1, open).Select(static n => (long)n)] };

        var refused = await Press(await Card(pull));

        Assert.Empty(_forge.Merges);
        Assert.Equal("SND-MERGE-003", refused.Error.Code);
        Assert.Contains(said, refused.Error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("PageLimit", "threads")]
    [InlineData("Unavailable", "inline-comments")]
    [InlineData("RateLimited", "reviews")]
    public async Task Threads_that_were_not_all_read_merge_nothing(string kind, string source)
    {
        var pull = Green(1);
        _forge.Observations[Link(1)] = _forge.Observations[Link(1)] with { Complete = false, Gaps = [new ObservedPullGap(kind, source, "cut short")] };

        var refused = await Press(await Card(pull));

        Assert.Empty(_forge.Merges);
        Assert.Contains("could not read every review thread", refused.Error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_required_check_list_that_cannot_be_read_still_merges()
    {
        var pull = Green(1);
        _forge.Observations[Link(1)] = _forge.Observations[Link(1)] with { Complete = false, Gaps = [new ObservedPullGap("Unsupported", "policy", "no access")] };

        var pressed = await Press(await Card(pull));

        Assert.True(pressed.IsSuccess, pressed.IsError ? pressed.Error.Message : null);
    }

    [Fact]
    public async Task A_lost_answer_while_it_still_shows_open_says_the_outcome_is_not_known_yet()
    {
        var card = await Card(Green(1));
        _forge.MergeFailure = Unreachable;

        var pressed = await Press(card);

        Assert.Equal("SND-MERGE-006", pressed.Error.Code);
        Assert.Contains("isn't known yet", pressed.Error.Message, StringComparison.Ordinal);
        Assert.Contains("asks GitHub again", pressed.Error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("can't be reached", pressed.Error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Required status check \"ci\" is expected.", "GitHub refused the merge: Required status check \"ci\" is expected; nothing was merged")]
    [InlineData("Not\r\nmergeable", "GitHub refused the merge: Not  mergeable; nothing was merged")]
    [InlineData("", "GitHub refused the merge; nothing was merged")]
    public async Task A_blocked_merge_keeps_the_forges_reason(string reason, string said)
    {
        var card = await Card(Green(1));
        _forge.MergeStatus = PullMergeStatus.Blocked;
        _forge.MergeReason = reason;

        var pressed = await Press(card);

        Assert.Contains(said, pressed.Error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_forbidden_merge_says_the_token_may_not_merge()
    {
        var card = await Card(Green(1));
        _forge.MergeFailure = SindriErrors.ForgeRepoRefused.With("AW-FORGE-009: Resource not accessible by personal access token");

        var pressed = await Press(card);

        Assert.Equal(SindriErrors.ForgeRepoRefused.Code, pressed.Error.Code);
        Assert.Contains("does not let Sindri's token merge", pressed.Error.Message, StringComparison.Ordinal);
        Assert.Contains("nothing was merged", pressed.Error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_closed_pull_request_is_named_as_closed()
    {
        var pull = Green(1);
        var card = await Card(pull);
        pull.State = PullState.Closed;

        var refused = await Press(card);

        Assert.Empty(_forge.Merges);
        Assert.Contains("acme/api#1 is closed; nothing was merged", refused.Error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null, "squash")]
    [InlineData("merge", "merge")]
    [InlineData("rebase", "rebase")]
    public async Task The_question_names_the_method_the_press_will_use(string? set, string method)
    {
        var card = await Card(Green(1));
        var profiles = new InMemoryProfiles();
        var profile = new SindriProfile(1, "t", Workflow: new WorkflowSettings(Pr: new PrSettings(MergeMethod: set)));
        _ = await profiles.Save(new LoadedProfile(profile, ProfileHashing.Of("p"u8), "/home/profile.yaml"), Token);

        var looked = await new GetCardMergeService(_rig.H.Cards(), Look(), profiles).Handle(new GetCardMergeRequest(card.Value), Token);

        Assert.Equal(method, looked.Value.Method);
    }
}
