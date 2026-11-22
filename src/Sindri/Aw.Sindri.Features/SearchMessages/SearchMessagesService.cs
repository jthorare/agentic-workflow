using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Messages;

namespace Aw.Sindri.Features.SearchMessages;

/// <summary>
/// Local search (messages spec §8.2, §9.8): the store's FTS index, best match first, each hit naming its conversation. The query is plain words, so any input
/// answers hits or none, never a syntax error. Slack's search and the Everything scope arrive in Release 3 and are refused. A session gets each hit's ts,
/// conversation and author id, never its text or an author's name (W17).
/// </summary>
/// <param name="store">messages.db.</param>
/// <param name="callers">The caller, for the session filter.</param>
internal sealed class SearchMessagesService(IMessagesStore store, ICallerContextAccessor callers) : IService<SearchMessagesRequest, SearchMessagesResponse>
{
    internal const int MaxHits = 50;

    public async ValueTask<Result<SearchMessagesResponse>> Handle(SearchMessagesRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Scope != MessageSearchScope.Local)
        {
            return SindriErrors.InvalidQuery.With("only the local scope is searched until Release 3 (scope=local)");
        }

        var hits = await store.Search(request.Query, MaxHits, cancellationToken).ConfigureAwait(false);
        if (hits.IsError)
        {
            return hits.Error;
        }

        var shown = MessageReadFilter.ShowsText(callers.Current) ? hits.Value : [.. hits.Value.Select(MessageReadFilter.WithoutText)];
        return new SearchMessagesResponse(shown, Limited: false);
    }
}
