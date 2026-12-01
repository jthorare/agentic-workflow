using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Messages;

namespace Aw.Sindri.Features.SearchMessages;

/// <summary>
/// Local search (messages spec §8.2, §9.8): the store's FTS index, best match first, each hit naming its conversation. The query is plain words, so any input
/// answers hits or none, never a syntax error. Slack's search and the Everything scope arrive in Release 3 and are refused. Search is the owner's (spec §8.4,
/// §11): even a hit without its text tells which conversations hold a word, so a session is refused (SND-AUTH-002) before the store is read.
/// </summary>
/// <param name="store">messages.db.</param>
/// <param name="callers">The caller: a session is refused.</param>
internal sealed class SearchMessagesService(IMessagesStore store, ICallerContextAccessor callers) : IService<SearchMessagesRequest, SearchMessagesResponse>
{
    internal const int MaxHits = 50;

    public async ValueTask<Result<SearchMessagesResponse>> Handle(SearchMessagesRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!MessageReadAccess.ShowsText(callers.Current))
        {
            return SindriErrors.AuthRefused.With("Messages search is the owner's: a hit tells which conversations hold the words, so a session can't search (fix: ask the owner, or read ids and counts with messages_list, messages_conversations and messages_thread)");
        }

        if (request.Scope != MessageSearchScope.Local)
        {
            return SindriErrors.InvalidQuery.With("only the local scope is searched until Release 3 (scope=local)");
        }

        var hits = await store.Search(request.Query, MaxHits, cancellationToken).ConfigureAwait(false);
        if (hits.IsError)
        {
            return hits.Error;
        }

        return new SearchMessagesResponse(hits.Value, Limited: false);
    }
}
