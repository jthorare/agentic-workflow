using System.Globalization;
using Aw.Kernel.Testing;

namespace Aw.Sindri.Ui.Tests.Memory;

/// <summary>#3244: Memory Expires reads date words ("Dec 5", "next fri", "2026-12-05") against the local day, disables Write on bad input, and sends the start of that day (UTC midnight, or the local one where that is later).</summary>
[Lane(TestLane.Unit)]
public sealed class MemoryExpiresDateTests
{
    private readonly MemoryFixture _f = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Expires_label_drops_the_iso_format_hint()
    {
        var page = await _f.Shown(Token);
        var store = Assert.Single(page.Stores);

        Assert.Equal("Expires on (optional)", store.ExpiresFieldName);
    }

    [Fact]
    public async Task Typing_a_date_word_shows_the_read_date_keeps_Write_on_and_sends_utc_midnight()
    {
        var page = await _f.Shown(Token);
        var store = Assert.Single(page.Stores);
        store.WriteText = "Standup moves on Mondays";

        store.WriteExpires = "Dec 5";

        Assert.Equal(("Sat 5 Dec 2026", string.Empty, true), (store.WriteExpiresPreview, store.WriteExpiresError, store.CanWrite));
        await store.Write(Token);
        var sent = Assert.Single(_f.Server.WrittenFacts).Body;
        Assert.Equal(new DateTimeOffset(2026, 12, 5, 0, 0, 0, TimeSpan.Zero), sent.ExpiresAt);
    }

    [Fact]
    public async Task Typing_an_unreadable_expiry_shows_an_error_and_turns_Write_off_until_cleared()
    {
        var page = await _f.Shown(Token);
        var store = Assert.Single(page.Stores);
        store.WriteText = "Standup moves on Mondays";

        store.WriteExpires = "soonish";

        Assert.Equal(string.Empty, store.WriteExpiresPreview);
        Assert.Contains("soonish", store.WriteExpiresError, StringComparison.Ordinal);
        Assert.False(store.CanWrite);
        await store.Write(Token);
        Assert.Empty(_f.Server.WrittenFacts);

        store.WriteExpires = string.Empty;

        Assert.Equal((string.Empty, string.Empty, true), (store.WriteExpiresPreview, store.WriteExpiresError, store.CanWrite));
    }

    [Fact]
    public async Task Writing_without_setting_expiry_succeeds_with_no_expiry()
    {
        var page = await _f.Shown(Token);
        var store = Assert.Single(page.Stores);
        store.WriteText = "Standup moves on Mondays";

        await store.Write(Token);

        Assert.Null(Assert.Single(_f.Server.WrittenFacts).Body.ExpiresAt);
    }

    [Theory]
    [InlineData("today")]
    [InlineData("2020-01-01")]
    public async Task Typing_today_or_a_past_date_disables_Write_live_and_sends_nothing(string typed)
    {
        var page = await _f.Shown(Token);
        var store = Assert.Single(page.Stores);
        store.WriteText = "Standup moves on Mondays";

        store.WriteExpires = typed;

        Assert.Equal((string.Empty, "That expiry has already passed. Pick a later date.", false), (store.WriteExpiresPreview, store.WriteExpiresError, store.CanWrite));
        await store.Write(Token);
        Assert.Empty(_f.Server.WrittenFacts);
        Assert.Equal("That expiry has already passed. Pick a later date.", store.WriteResult);
    }

    [Theory]
    [InlineData(-8, "2026-01-02T02:00:00Z", "tomorrow", "Fri 2 Jan 2026", "2026-01-02T00:00:00-08:00")]   // Thursday 18:00 there
    [InlineData(-8, "2026-01-02T02:00:00Z", "fri", "Fri 2 Jan 2026", "2026-01-02T00:00:00-08:00")]
    [InlineData(11, "2026-01-01T22:00:00Z", "tomorrow", "Sat 3 Jan 2026", "2026-01-03T00:00:00Z")]   // Friday 09:00 there
    public async Task A_date_word_is_read_against_the_local_day(int hours, string now, string typed, string preview, string sent)
    {
        var offset = TimeSpan.FromHours(hours);
        _f.Clock.SetLocalTimeZone(TimeZoneInfo.CreateCustomTimeZone("test", offset, "test", "test"));
        _f.Clock.SetUtcNow(DateTimeOffset.Parse(now, CultureInfo.InvariantCulture));
        var page = await _f.Shown(Token);
        var store = Assert.Single(page.Stores);
        store.WriteText = "Standup moves on Mondays";

        store.WriteExpires = typed;

        Assert.Equal((preview, string.Empty, true), (store.WriteExpiresPreview, store.WriteExpiresError, store.CanWrite));
        await store.Write(Token);
        Assert.Equal(DateTimeOffset.Parse(sent, CultureInfo.InvariantCulture), Assert.Single(_f.Server.WrittenFacts).Body.ExpiresAt);
    }
}
