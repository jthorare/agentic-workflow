using Aw.Context.Core.Engine;
using Aw.Context.Core.Graph;
using Aw.Context.Core.Results;

namespace Aw.Context.Features.QueryContext;

/// <summary>
/// Puts the ranked page of code files into an answer (#3673) and names the cursor of the next page (#4583). The records and the code files
/// are two ranked lists, so the cursor holds both positions ("records:code"): the next page continues each list where this one stopped,
/// with the same limit for both, and never reads or returns the rest of either list at once.
/// </summary>
internal static class CodePaging
{
    internal static ContextResult WithCodePage(this ContextResult result, ContextQuery query, IReadOnlyList<ContextRepo> repos)
    {
        var offset = query.Window?.CodeOffset ?? query.Window?.Offset ?? 0;
        var code = result.Sections.FirstOrDefault(s => s.Name == "code");
        var page = code is null ? null : RankCode(code, query, repos, offset);
        var codeEnd = page is null ? 0 : Math.Min(offset, page.Total) + page.Items.Count;
        var next = Next(result.Matches, (codeEnd, page?.Total ?? 0));
        return ReplaceCode(result, page) with { CodeMatched = page?.Total, NextCursor = next };
    }

    private static RankedPage RankCode(ResultSection code, ContextQuery query, IReadOnlyList<ContextRepo> repos, int offset)
    {
        var limit = query.Window?.CodeLimit ?? query.Window?.Limit ?? CodeRanker.DefaultLimit;
        return CodeRanker.Rank(code.Items, query.Text ?? query.Symbol, query.Symbol, (offset, limit), item => IsDemoted(item, repos));
    }

    private static bool IsDemoted(ResultItem item, IReadOnlyList<ContextRepo> repos) =>
        item.Node is { } node && NodeKey.TryFrom(node, out var key) && DemotedCode.IsDemoted(key, repos);

    private static ContextResult ReplaceCode(ContextResult result, RankedPage? page) =>
        page is null ? result : result with { Sections = [.. result.Sections.Select(s => s.Name == "code" ? s with { Items = page.Items } : s)] };

    // A cursor when either list has more; each list's position is where its page stopped.
    private static string? Next(RecordMatches? matches, (int CodeEnd, int CodeTotal) code)
    {
        var recordEnd = matches is null ? 0 : matches.Offset + matches.Read;
        var moreRecords = matches is not null && recordEnd < matches.Matched;
        return moreRecords || code.CodeEnd < code.CodeTotal ? QueryWindow.Cursor(recordEnd, code.CodeEnd) : null;
    }
}
