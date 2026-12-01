using System.Globalization;
using Aw.Context.Core.Engine;
using Aw.Context.Core.Results;
using Aw.Context.Features.QueryContext;

namespace Aw.Context.Tests.QueryContext;

/// <summary>
/// #4583: the second page of a context answer continues each ranked list where the first stopped. The cursor holds both positions
/// ("records:code"); both lists share the page's limit, so the next page never skips ranks 11-25, never reads every record from
/// rank 26 on (#3370's deadline) and never returns every remaining code file at once.
/// </summary>
public sealed class CodePagingTests
{
    private const int CodeFiles = 60;
    private const int Matched = 40;

    private static ResultItem Code(int i) =>
        new("code", $"code:src/Other/File{i.ToString("D3", CultureInfo.InvariantCulture)}.cs", "f", "implements feature:x", Score: null, ["implements→feature:x"], Provenance.Deterministic, Confirmed: false, Trust.Untrusted, ["C1"])
        { Depth = 2 };

    // An answer whose records were windowed (matches says where) and whose code section holds every code file.
    private static ContextResult Answer(QueryWindow? window, ContextQuery query)
    {
        var offset = window?.Offset ?? 0;
        var read = Math.Clamp(Matched - offset, 0, window?.Limit ?? QueryWindow.DefaultRecordLimit);
        var code = new ResultSection("code", [.. Enumerable.Range(0, CodeFiles).Select(Code)]);
        return new ContextResult(ContextResult.CurrentSchemaVersion, QueryId.From("q_test"), query, [], null, DateTimeOffset.UnixEpoch, [code], [], [], [], new Dictionary<string, Citation>())
        { Matches = new RecordMatches(Matched, offset, read) };
    }

    private static ContextResult Page(QueryWindow? window)
    {
        var query = new ContextQuery("other") { Window = window };
        return Answer(window, query).WithCodePage(query, []);
    }

    private static List<string?> Nodes(ContextResult result) => [.. result.Sections.Single(static s => s.Name == "code").Items.Select(static i => i.Node)];

    [Fact, Trait("Lane", "unit")]
    public void The_first_page_returns_25_code_files_and_a_cursor_for_both_lists()
    {
        var first = Page(window: null);

        Assert.Equal(25, Nodes(first).Count);
        Assert.Equal(CodeFiles, first.CodeMatched);
        Assert.Equal("10:25", first.NextCursor);
    }

    [Fact, Trait("Lane", "unit")]
    public void The_second_page_continues_at_rank_26_and_does_not_return_the_rest_at_once()
    {
        var first = Page(window: null);
        var window = QueryWindow.FromCursor(first.NextCursor!, limit: null);

        var second = Page(window);

        Assert.Equal(new QueryWindow(10, QueryWindow.DefaultRecordLimit) { CodeOffset = 25, CodeLimit = 25 }, window);
        Assert.Equal(25, Nodes(second).Count);   // why: 35 files were left, a page returns 25
        Assert.Empty(Nodes(first).Intersect(Nodes(second), StringComparer.Ordinal));
        Assert.Equal(new RecordMatches(Matched, Offset: 10, Read: 10), second.Matches);   // records 11-20: not 11-25, not 11 to the end
        Assert.Equal("20:50", second.NextCursor);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_limit_with_the_cursor_applies_to_records_and_code_files_alike()
    {
        var window = QueryWindow.FromCursor("10:25", limit: 5);

        var page = Page(window);

        Assert.Equal(5, Nodes(page).Count);
        Assert.Equal(new RecordMatches(Matched, Offset: 10, Read: 5), page.Matches);
        Assert.Equal("15:30", page.NextCursor);
    }

    [Fact, Trait("Lane", "unit")]
    public void The_page_that_ends_both_lists_has_no_cursor()
    {
        var page = Page(QueryWindow.FromCursor("30:50", limit: null));

        Assert.Equal(10, Nodes(page).Count);
        Assert.Null(page.NextCursor);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("")]
    [InlineData("a:b")]
    [InlineData("1:2:3")]
    [InlineData("-1:0")]
    public void A_cursor_that_is_not_two_whole_numbers_names_no_page(string cursor) =>
        Assert.Null(QueryWindow.FromCursor(cursor, limit: null));

    [Fact, Trait("Lane", "unit")]
    public void One_whole_number_is_the_position_of_both_lists() =>
        Assert.Equal(new QueryWindow(7, 10) { CodeOffset = 7, CodeLimit = 25 }, QueryWindow.FromCursor("7", limit: null));
}
