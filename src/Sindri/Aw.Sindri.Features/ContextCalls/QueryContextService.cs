using System.Globalization;
using Aw.Context.Core;
using Aw.Context.Core.Engine;
using Aw.Context.Core.Facade;
using Aw.Context.Core.Results;
using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Items;

namespace Aw.Sindri.Features.ContextCalls;

/// <summary>Answers a context question through the engine, in the current caller's scope.</summary>
internal sealed class QueryContextService(ContextScopes scopes, IContextEngine engine, IItemResolver items, ICallerContextAccessor callers) : IService<QueryContextRequest, ContextResult>
{
    public async ValueTask<Result<ContextResult>> Handle(QueryContextRequest request, CancellationToken cancellationToken)
    {
        var depth = QueryRules.ParseDepth(request.Depth);
        var window = Window(request.Limit, request.Offset, request.After);
        var diff = request.Diff is null ? (Result<DiffRange?>)(DiffRange?)null : DiffRange.Parse(request.Diff).Map<DiffRange?>(d => d);
        var repo = request.Repo is null ? (Result<ContextRepoName?>)(ContextRepoName?)null : Repo(request.Repo);
        var scope = await scopes.Current(cancellationToken).ConfigureAwait(false);
        var item = await ItemKeys.Resolve(request.Item, items, callers.Current, cancellationToken).ConfigureAwait(false);
        return item.IsError ? item.Error
            : diff.IsError ? diff.Error
            : repo.IsError ? repo.Error
            : depth.IsError ? depth.Error
            : window.IsError ? window.Error
            : scope.IsError ? scope.Error
            : await engine.Query(new ContextQuery(request.Q, request.Node, item.Value, request.Symbol, depth.Value, Budget: null, request.Draft, diff.Value, repo.Value) { MapVersion = request.MapVersion, Hops = request.Hops, Concept = request.Concept, Window = window.Value },
                scope.Value, cancellationToken).ConfigureAwait(false);
    }

    // The page of ranked records to read (#3370): neither = the default first page (#3673); an offset alone reads from there to the end.
    // An 'after' cursor (#4583) continues both ranked lists where the last page stopped and shares the limit, the default when none: it never reads the rest.
    private static Result<QueryWindow?> Window(string? limit, string? offset, string? after)
    {
        var bad = ContextErrors.QueryInvalid.With("limit is a whole number of 1 or more, offset a whole number of 0 or more and after the nextCursor of the previous answer");
        if (limit is null && offset is null && after is null)
        {
            return (QueryWindow?)null;
        }

        var limitOk = TryLimit(limit, out var take);
        if (offset is null && after is not null)
        {
            return limitOk && QueryWindow.FromCursor(after, limit is null ? null : take) is { } next ? next : bad;
        }

        return limitOk && TryOffset(offset, out var skip) ? new QueryWindow(skip, take) : bad;
    }

    // No limit = the rest (int.MaxValue); a given one is a whole number of 1 or more.
    private static bool TryLimit(string? limit, out int take)
    {
        take = int.MaxValue;
        return limit is null || (int.TryParse(limit, NumberStyles.None, CultureInfo.InvariantCulture, out take) && take >= 1);
    }

    // No offset = from the start; a given one is a whole number of 0 or more.
    private static bool TryOffset(string? offset, out int skip)
    {
        skip = 0;
        return offset is null || int.TryParse(offset, NumberStyles.None, CultureInfo.InvariantCulture, out skip);
    }

    private static Result<ContextRepoName?> Repo(string name) =>
        ContextRepoName.TryFrom(name, out var repo)
            ? (ContextRepoName?)repo
            : ContextErrors.QueryInvalid.With("a repo names a profile repo: 1 to 100 letters, digits, '.', '_' or '-'");
}
