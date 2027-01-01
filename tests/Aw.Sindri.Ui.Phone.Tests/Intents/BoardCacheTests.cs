using Aw.Sindri.Ui.Phone.Intents;

namespace Aw.Sindri.Ui.Phone.Tests.Intents;

/// <summary>Tests for <see cref="BoardCache"/> spoken board name resolution.</summary>
[Trait("Lane", "unit")]
public sealed class BoardCacheTests
{
    [Fact]
    public void BoardCache_resolves_exact_case_insensitive_and_unique_prefix_and_flags_ambiguous_matches()
    {
        var cache = new BoardCache();
        cache.Update("studio",
        [
            new BoardSummary("brd_ios", "Sindri iOS", AutoMove: true, DefaultColumn: "Backlog"),
            new BoardSummary("brd_backend", "Sindri iOS Backend", AutoMove: false, DefaultColumn: "Backlog"),
            new BoardSummary("brd_web", "Web App", AutoMove: false, DefaultColumn: "Todo"),
        ]);

        // Exact id match
        var byId = cache.Resolve("studio", "brd_backend");
        Assert.Equal(BoardMatchKind.Matched, byId.Kind);
        Assert.Equal("brd_backend", byId.Board?.Id);

        // Case-insensitive exact name match wins over prefix match ("Sindri iOS" vs "Sindri iOS Backend")
        var exactName = cache.Resolve("studio", "  sindri ios ");
        Assert.Equal(BoardMatchKind.Matched, exactName.Kind);
        Assert.Equal("brd_ios", exactName.Board?.Id);

        // Unique prefix match
        var uniquePrefix = cache.Resolve("studio", "web");
        Assert.Equal(BoardMatchKind.Matched, uniquePrefix.Kind);
        Assert.Equal("brd_web", uniquePrefix.Board?.Id);

        // Ambiguous prefix match
        var ambiguous = cache.Resolve("studio", "sindri");
        Assert.Equal(BoardMatchKind.Ambiguous, ambiguous.Kind);
        Assert.Null(ambiguous.Board);
        Assert.NotNull(ambiguous.Candidates);
        Assert.Equal(2, ambiguous.Candidates.Count);

        // Not found
        var missing = cache.Resolve("studio", "nonexistent");
        Assert.Equal(BoardMatchKind.NotFound, missing.Kind);

        // Invalidate single computer
        cache.Invalidate("studio");
        Assert.False(cache.TryGet("studio", out _));
    }
}
