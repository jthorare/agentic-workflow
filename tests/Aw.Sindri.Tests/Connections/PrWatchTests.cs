using Aw.Kernel.Testing;
using Aw.Sindri.Core.Connections.Polling;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Connections;

/// <summary>#5511 PR 1: bot noise is dropped, and a pull request's burst goes out once it is quiet.</summary>
[Lane(TestLane.Unit)]
public sealed class PrWatchTests
{
    private static readonly DateTimeOffset _now = new(2026, 12, 18, 12, 0, 0, TimeSpan.Zero);

    private static PolledEvent Event(string key, EventKind kind, int secondsAgo, string number = "7", string? commenter = null, string? body = null, string head = "aaa")
    {
        var fields = new Dictionary<string, string>(StringComparer.Ordinal) { ["repo"] = "acme/app", ["number"] = number, ["headSha"] = head };
        if (commenter is not null)
        {
            fields["commenter"] = commenter;
            fields["body"] = body ?? string.Empty;
        }

        return new PolledEvent(key, kind, _now.AddSeconds(-secondsAgo), fields);
    }

    [Theory]
    [InlineData("linear[bot]", "Linked to ENG-1", true)]
    [InlineData("mintlify[bot]", "Preview ready", true)]
    [InlineData("claude[bot]", "⏳ Planning...", true)]
    [InlineData("claude[bot]", "", true)]
    [InlineData("coderabbitai[bot]", "This loop never ends when the list is empty.", false)]
    [InlineData("ada", "⏳ Planning...", false)]
    [InlineData("ada", "Quote: \"⏳ Planning...\" is what the bot said, please fix", false)]
    public void Only_a_bot_can_be_noise(string login, string body, bool noise) =>
        Assert.Equal(noise, PrWatchEventFilter.IsNoise(Event("k", EventKind.GitHubPrComment, 1, commenter: login, body: body)));

    [Fact]
    public void Events_other_than_comments_are_never_noise() =>
        Assert.False(PrWatchEventFilter.IsNoise(Event("k", EventKind.GitHubPrMerged, 1)));

    [Fact]
    public void A_busy_pull_request_holds_its_burst_events()
    {
        var events = new[] { Event("a", EventKind.GitHubPrComment, 200, commenter: "ada", body: "x"), Event("b", EventKind.GitHubPrComment, 10, commenter: "ada", body: "y") };

        Assert.Empty(PrBurstDebounce.Settle(events, _now, TimeSpan.FromSeconds(90)));
    }

    [Fact]
    public void A_quiet_pull_request_sends_every_event_and_another_pull_request_is_not_held_by_it()
    {
        var events = new[] { Event("a", EventKind.GitHubPrComment, 200, commenter: "ada", body: "x"), Event("b", EventKind.GitHubPrComment, 100, commenter: "ada", body: "y"), Event("c", EventKind.GitHubPrComment, 5, number: "8", commenter: "ada", body: "z") };

        Assert.Equal("a,b", string.Join(',', PrBurstDebounce.Settle(events, _now, TimeSpan.FromSeconds(90)).Select(static e => e.DeliveryKey)));
    }

    [Fact]
    public void A_merge_goes_out_at_once_even_in_a_burst()
    {
        var events = new[] { Event("m", EventKind.GitHubPrMerged, 1), Event("u", EventKind.GitHubPrUpdated, 1) };

        Assert.Equal("m", string.Join(',', PrBurstDebounce.Settle(events, _now, TimeSpan.FromSeconds(90)).Select(static e => e.DeliveryKey)));
    }

    [Fact]
    public void Pushes_to_one_head_collapse_to_the_newest()
    {
        var events = new[] { Event("u1", EventKind.GitHubPrUpdated, 300), Event("u2", EventKind.GitHubPrUpdated, 200), Event("u3", EventKind.GitHubPrUpdated, 150, head: "bbb") };

        Assert.Equal("u2,u3", string.Join(',', PrBurstDebounce.Settle(events, _now, TimeSpan.FromSeconds(90)).Select(static e => e.DeliveryKey)));
    }

    [Fact]
    public void A_zero_window_turns_the_hold_off()
    {
        var events = new[] { Event("a", EventKind.GitHubPrComment, 1, commenter: "ada", body: "x") };

        _ = Assert.Single(PrBurstDebounce.Settle(events, _now, TimeSpan.Zero));
    }

    [Fact]
    public async Task The_github_poller_holds_a_burst_and_delivers_it_once_the_window_is_off()
    {
        var provider = new FakeProvider();
        provider.AddGitHubEvent(ProviderFixtures.GitHubReviewRequested("1002", "acme/app", 43, "Add retries", "bob", "ada", "2026-11-08T10:01:00Z"));
        var ct = TestContext.Current.CancellationToken;
        using var held = PollerHarness.For("github", provider, burstWindow: PrBurstDebounce.DefaultWindow);
        using var open = PollerHarness.For("github", provider);

        var hold = await held.Poller.Poll(held.Connection, EventKind.GitHubPrReviewRequested, "2026-11-08T09:00:00Z", ct);
        var sent = await open.Poller.Poll(open.Connection, EventKind.GitHubPrReviewRequested, "2026-11-08T09:00:00Z", ct);

        Assert.Empty(hold.Value.Events);
        _ = Assert.Single(sent.Value.Events);
    }
}
