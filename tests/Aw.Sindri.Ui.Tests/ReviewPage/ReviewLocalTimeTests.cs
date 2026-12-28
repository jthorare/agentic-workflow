using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Tests.Reviews;

namespace Aw.Sindri.Ui.Tests.ReviewPage;

/// <summary>Issue 5670: a time the server's words name is said in the app's local time, on the review page and on the Reviews list.</summary>
[Lane(TestLane.Unit)]
public sealed class ReviewLocalTimeTests
{
    private static readonly TimeZoneInfo _zone = TimeZoneInfo.CreateCustomTimeZone("test+05", TimeSpan.FromHours(5), "test+05", "test+05");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_cached_pages_as_of_note_is_in_local_time()
    {
        var f = new ReviewPageFixture();
        f.Clock.SetLocalTimeZone(_zone);
        f.Serve("offline-cached");

        var page = await f.Opened(Token);

        Assert.Equal("as of 05:00, the PR may have moved", page.OfflineText);
    }

    [Fact]
    public async Task The_earlier_threads_note_is_in_local_time()
    {
        var f = new ReviewPageFixture();
        f.Clock.SetLocalTimeZone(_zone);

        var page = await f.Opened("full", json => json["strip"]!.AsArray().Add(new JsonObject
        {
            ["panel"] = "conversation",
            ["text"] = "threads from 00:00, couldn't read them again",
            ["at"] = "2026-01-01T00:00:00Z",
        }), Token);

        var part = page.Strip.Single(s => string.Equals(s.Panel, "conversation", StringComparison.Ordinal));
        Assert.Equal("threads from 05:00, couldn't read them again", part.Text);
    }

    [Fact]
    public async Task The_stale_lists_time_is_local()
    {
        var f = new ReviewsFixture();
        f.Clock.SetLocalTimeZone(_zone);
        f.Serve("github-failing");

        var page = await f.Shown(Token);

        Assert.Equal("PR list is from 04:45. GitHub didn't answer. These PRs may be stale.", page.StaleText);
    }
}
