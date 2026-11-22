using System.Globalization;
using System.Text.Json;
using Aw.Context.Core;
using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Messages;
using Aw.Sindri.Features.GetConversationMessages;
using Aw.Sindri.Features.GetMessagesStatus;
using Aw.Sindri.Features.GetMessageThread;
using Aw.Sindri.Features.ListConversations;
using Aw.Sindri.Features.ListMessageRows;
using Aw.Sindri.Features.SearchMessages;
using ModelContextProtocol.Protocol;

namespace Aw.Sindri.Host.Mcp;

/// <summary>The Messages read tools' handlers: bind the arguments, call one service, summarise without repeating any text.</summary>
internal static partial class MessagesTools
{
    private const int DefaultRows = 50;

    private const int WindowLines = 50;

    private static async ValueTask<CallToolResult> CallStatus(IServiceProvider services, IDictionary<string, JsonElement>? arguments, CancellationToken ct)
    {
        if (McpArguments.None(Status, arguments) is { } refused)
        {
            return McpResults.Failure(services, refused);
        }

        var answer = await services.GetRequiredService<IService<GetMessagesStatusRequest, GetMessagesStatusResponse>>().Handle(new GetMessagesStatusRequest(), ct).ConfigureAwait(false);
        return McpResults.From(services, answer, static s => string.Create(CultureInfo.InvariantCulture, $"{s.State} · path {s.Path} · {s.Gaps} gaps"));
    }

    private static async ValueTask<CallToolResult> CallList(IServiceProvider services, IDictionary<string, JsonElement>? arguments, CancellationToken ct)
    {
        var request = ListRequest(arguments);
        if (request.IsError)
        {
            return McpResults.Failure(services, request.Error);
        }

        var answer = await services.GetRequiredService<IService<ListMessageRowsRequest, ListMessageRowsResponse>>().Handle(request.Value, ct).ConfigureAwait(false);
        return McpResults.From(services, answer, static rows => string.Create(CultureInfo.InvariantCulture, $"{rows.Rows.Count} of {rows.Count} rows{(rows.Next is null ? string.Empty : "; more after 'next'")}"), ListFence);
    }

    private static async ValueTask<CallToolResult> CallConversations(IServiceProvider services, IDictionary<string, JsonElement>? arguments, CancellationToken ct)
    {
        var starred = McpArguments.Only(Conversations, arguments, "starred") is { } refused ? refused : McpArguments.OptionalBool(Conversations, arguments, "starred");
        if (starred.IsError)
        {
            return McpResults.Failure(services, starred.Error);
        }

        var answer = await services.GetRequiredService<IService<ListConversationsRequest, ListConversationsResponse>>().Handle(new ListConversationsRequest(starred.Value, Query: null), ct).ConfigureAwait(false);
        return McpResults.From(services, answer, static listed => string.Create(CultureInfo.InvariantCulture, $"{listed.Conversations.Count} conversations"), ConversationsFence);
    }

    private static async ValueTask<CallToolResult> CallThread(IServiceProvider services, IDictionary<string, JsonElement>? arguments, CancellationToken ct)
    {
        var place = McpArguments.Only(Thread, arguments, "conversation", "ts") is { } refused ? refused : ThreadPlace(arguments);
        return place.IsError ? McpResults.Failure(services, place.Error) : await ReadThread(services, place.Value, ct).ConfigureAwait(false);
    }

    private static async ValueTask<CallToolResult> CallShow(IServiceProvider services, IDictionary<string, JsonElement>? arguments, CancellationToken ct)
    {
        if (!MessageReadFilter.ShowsText(services.GetRequiredService<ICallerContextAccessor>().Current))
        {
            return McpResults.Failure(services, SindriErrors.AuthRefused.With(
                "messages_show prints message text, which is the owner's (fix: read ids and counts with messages_list, messages_conversations and messages_thread, or ask the owner)"));
        }

        var shown = ShowArguments(arguments);
        if (shown.IsError)
        {
            return McpResults.Failure(services, shown.Error);
        }

        var (conversation, thread, before) = shown.Value;
        if (thread is { } root)
        {
            return await ReadThread(services, (conversation, root), ct).ConfigureAwait(false);
        }

        var answer = await services.GetRequiredService<IService<GetConversationMessagesRequest, GetConversationMessagesResponse>>()
            .Handle(new GetConversationMessagesRequest(conversation, before, After: null, WindowLines), ct).ConfigureAwait(false);
        return McpResults.From(services, answer, static w => string.Create(CultureInfo.InvariantCulture, $"{w.Lines.Count} lines, {w.Gaps.Count} gaps in {w.Conversation}"), WindowFence);
    }

    private static async ValueTask<CallToolResult> CallSearch(IServiceProvider services, IDictionary<string, JsonElement>? arguments, CancellationToken ct)
    {
        var request = SearchRequest(arguments);
        if (request.IsError)
        {
            return McpResults.Failure(services, request.Error);
        }

        // why: the service refuses a session (SND-AUTH-002) before it reads the store, as the route does
        var answer = await services.GetRequiredService<IService<SearchMessagesRequest, SearchMessagesResponse>>().Handle(request.Value, ct).ConfigureAwait(false);
        return McpResults.From(services, answer, static hits => string.Create(CultureInfo.InvariantCulture, $"{hits.Hits.Count} hits"), SearchFence);
    }

    private static async ValueTask<CallToolResult> ReadThread(IServiceProvider services, (string Conversation, MessageTs Ts) place, CancellationToken ct)
    {
        var answer = await services.GetRequiredService<IService<GetMessageThreadRequest, GetMessageThreadResponse>>().Handle(new GetMessageThreadRequest(place.Conversation, place.Ts), ct).ConfigureAwait(false);
        return McpResults.From(services, answer, static t => string.Create(CultureInfo.InvariantCulture, $"a root and {t.Replies.Count} replies"), ThreadFence);
    }

    private static Result<ListMessageRowsRequest> ListRequest(IDictionary<string, JsonElement>? arguments)
    {
        if (McpArguments.Only(List, arguments, "list", "max", "after") is { } refused)
        {
            return refused;
        }

        var list = McpArguments.RequiredString(List, arguments, "list", "needs-reply").Bind(ListOf);
        var max = McpArguments.OptionalLong(List, arguments, "max", 1, 200);
        var after = McpArguments.OptionalString(List, arguments, "after");
        return list.IsError ? list.Error
            : max.IsError ? max.Error
            : after.IsError ? after.Error
            : new ListMessageRowsRequest(list.Value, after.Value, (int)(max.Value ?? DefaultRows));
    }

    private static Result<(string Conversation, MessageTs? Thread, MessageTs? Before)> ShowArguments(IDictionary<string, JsonElement>? arguments)
    {
        var conversation = McpArguments.Only(Show, arguments, "conversation", "thread", "before") is { } refused ? refused : McpArguments.RequiredString(Show, arguments, "conversation", "C0HARBOR");
        var thread = McpArguments.OptionalString(Show, arguments, "thread").Bind(t => OptionalTs("thread", t));
        var before = McpArguments.OptionalString(Show, arguments, "before").Bind(b => OptionalTs("before", b));
        if (conversation.IsError || thread.IsError || before.IsError)
        {
            return conversation.IsError ? conversation.Error : thread.IsError ? thread.Error : before.Error;
        }

        return OneOf(conversation.Value, thread.Value, before.Value);
    }

    private static Result<(string Conversation, MessageTs? Thread, MessageTs? Before)> OneOf(string conversation, MessageTs? thread, MessageTs? before) =>
        thread is not null && before is not null
            ? ContextErrors.McpArgumentsInvalid.With("'before' pages a conversation; a thread shows whole (fix: pass 'thread' or 'before', not both)")
            : (conversation, thread, before);

    private static Result<SearchMessagesRequest> SearchRequest(IDictionary<string, JsonElement>? arguments)
    {
        var query = McpArguments.Only(Search, arguments, "query", "scope") is { } refused ? refused : McpArguments.RequiredString(Search, arguments, "query", "fare table");
        var scope = McpArguments.OptionalString(Search, arguments, "scope").Bind(ScopeOf);
        return query.IsError ? query.Error
            : scope.IsError ? scope.Error
            : new SearchMessagesRequest(query.Value, scope.Value);
    }

    private static Result<(string Conversation, MessageTs Ts)> ThreadPlace(IDictionary<string, JsonElement>? arguments)
    {
        var conversation = McpArguments.RequiredString(Thread, arguments, "conversation", "C0HARBOR");
        var ts = McpArguments.RequiredString(Thread, arguments, "ts", "1767771000.000100").Bind(t => OptionalTs("ts", t));
        return conversation.IsError ? conversation.Error
            : ts.IsError ? ts.Error
            : (conversation.Value, ts.Value.GetValueOrDefault());
    }

    private static Result<MessageTs?> OptionalTs(string name, string? text)
    {
        if (text is null)
        {
            return (MessageTs?)null;
        }

        return MessageTs.TryParse(text, out var ts)
            ? ts
            : ContextErrors.McpArgumentsInvalid.With($"'{name}' is not a Slack ts (fix: seconds, a dot and six digits, such as 1767771000.000100)");
    }

    private static Result<MessageList> ListOf(string slug) => slug switch
    {
        "needs-reply" => MessageList.NeedsReply,
        "unread" => MessageList.Unread,
        "later" => MessageList.Later,
        "drafts" => MessageList.Drafts,
        _ => ContextErrors.McpArgumentsInvalid.With($"'{slug}' is not a list (fix: needs-reply, unread, later or drafts)"),
    };

    private static Result<MessageSearchScope> ScopeOf(string? scope) => scope switch
    {
        null or "local" => MessageSearchScope.Local,
        "slack" => MessageSearchScope.Slack,
        "everything" => MessageSearchScope.Everything,
        _ => ContextErrors.McpArgumentsInvalid.With($"'{scope}' is not a search scope (fix: local)"),
    };
}
