using Aw.Kernel.Testing;

namespace Aw.Sindri.Ui.Tests.Memory;

/// <summary>#3244: Memory Expires reads date words ("Dec 5", "next fri", "2026-12-05") live, disables Write on bad input, and sends UTC midnight.</summary>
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

    [Fact]
    public async Task Negative_utc_offset_after_utc_midnight_previews_and_sends_tomorrow_in_utc()
    {
        var zone = TimeZoneInfo.CreateCustomTimeZone("UTC-8", TimeSpan.FromHours(-8), "UTC-8", "UTC-8");
        _f.Clock.SetLocalTimeZone(zone);
        _f.Clock.SetUtcNow(new DateTimeOffset(2026, 1, 2, 2, 0, 0, TimeSpan.Zero));   // 2026-01-01 18:00-08:00 local, 2026-01-02 UTC
        var page = await _f.Shown(Token);
        var store = Assert.Single(page.Stores);
        store.WriteText = "Standup moves on Mondays";

        store.WriteExpires = "tomorrow";

        Assert.Equal(("Sat 3 Jan 2026", string.Empty, true), (store.WriteExpiresPreview, store.WriteExpiresError, store.CanWrite));
        await store.Write(Token);
        Assert.Equal(new DateTimeOffset(2026, 1, 3, 0, 0, 0, TimeSpan.Zero), Assert.Single(_f.Server.WrittenFacts).Body.ExpiresAt);
    }
}
