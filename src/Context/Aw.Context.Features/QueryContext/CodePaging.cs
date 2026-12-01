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
        var window = query.Window;
        var offset = window?.CodeOffset ?? window?.Offset ?? 0;
        var code = result.Sections.FirstOrDefault(s => s.Name == "code");
        var page = code is null ? null : CodeRanker.Rank(code.Items, query.Text ?? query.Symbol, query.Symbol, (offset, window?.CodeLimit ?? window?.Limit ?? CodeRanker.DefaultLimit),
            item => item.Node is { } node && NodeKey.TryFrom(node, out var key) && DemotedCode.IsDemoted(key, repos));
        var sections = page is null ? result.Sections : result.Sections.Select(s => s.Name == "code" ? s with { Items = page.Items } : s).ToList();
        var codeEnd = page is null ? 0 : Math.Min(offset, page.Total) + page.Items.Count;
        return result with { Sections = sections, CodeMatched = page?.Total, NextCursor = Next(result.Matches, (codeEnd, page?.Total ?? 0)) };
    }

    // A cursor when either list has more; each list's position is where its page stopped.
    private static string? Next(RecordMatches? matches, (int CodeEnd, int CodeTotal) code)
    {
        var recordEnd = matches is null ? 0 : matches.Offset + matches.Read;
        var moreRecords = matches is not null && recordEnd < matches.Matched;
        return moreRecords || code.CodeEnd < code.CodeTotal ? QueryWindow.Cursor(recordEnd, code.CodeEnd) : null;
    }
}
