using System.Globalization;
using System.Text;
using Aw.Sindri.Core.Messages;
using Aw.Sindri.Features.GetConversationMessages;
using Aw.Sindri.Features.GetMessagesStatus;
using Aw.Sindri.Features.GetMessageThread;
using Aw.Sindri.Features.ListConversations;
using Aw.Sindri.Features.ListMessageRows;
using Aw.Sindri.Features.SearchMessages;

namespace Aw.Sindri.Host.Commands;

/// <summary>
/// The text of the 'sindri messages' reads (messages spec §8.4). Every Slack string (message text, a display name, a conversation name) goes through
/// <see cref="Mrkdwn.ToDisplay"/>, so a control or bidi character never reaches the terminal, and a line's newlines become indented lines, so a message
/// can't fake a line of its own. With <c>text</c> false (a session) no message text or name is printed, whatever the body holds.
/// </summary>
internal static class MessagesText
{
    private const int RowText = 80;
    private const string Indent = "      ";

    internal static string Status(GetMessagesStatusResponse status)
    {
        ArgumentNullException.ThrowIfNull(status);
        var text = new StringBuilder();
        _ = text.Append("messages: ").AppendLine(status.State);
        _ = text.AppendLine(Invariant($"path {status.Path}, last read {(status.LastRead is { } read ? Time(read) : "never")}, {status.Gaps} {(status.Gaps == 1 ? "gap" : "gaps")}"));
        _ = text.Append("scopes: ").AppendLine(status.Scopes.Count == 0 ? "none recorded" : string.Join(", ", status.Scopes));
        if (status.RateLimit is { } wait)
        {
            _ = text.Append("rate limit: ").AppendLine(wait);
        }

        return text.ToString();
    }

    internal static string List(ListMessageRowsResponse rows, bool text)
    {
        ArgumentNullException.ThrowIfNull(rows);
        var shown = new StringBuilder(Invariant($"{Slug(rows.List)}: {rows.Rows.Count} of {rows.Count} {(rows.Count == 1 ? "row" : "rows")}\n"));
        foreach (var row in rows.Rows)
        {
            _ = shown.Append(Invariant($"  {row.Key}  {Word(row.Kind)}  {ClassWord(row.Class)}  newest {row.Newest.Value}"));
            _ = text && row.NewestText.Length > 0 ? shown.Append("  ").AppendLine(OneLine(row.NewestText)) : shown.AppendLine();
        }

        if (rows.Next is not null)
        {
            _ = shown.AppendLine("more rows: pass a bigger --max");
        }

        return shown.ToString();
    }

    internal static string Conversations(ListConversationsResponse conversations, bool text)
    {
        ArgumentNullException.ThrowIfNull(conversations);
        if (conversations.Conversations.Count == 0)
        {
            return "No conversations yet.\n";
        }

        var shown = new StringBuilder();
        foreach (var c in conversations.Conversations)
        {
            var name = text && c.Name is { Length: > 0 } n ? "  " + OneLine(n) : string.Empty;
            _ = shown.AppendLine(Invariant($"  {c.Conversation}  {Word(c.Kind)}{name}{(c.Starred ? "  starred" : string.Empty)}  {c.Unread} unread"));
        }

        return shown.ToString();
    }

    internal static string Thread(string conversation, GetMessageThreadResponse thread, bool text)
    {
        ArgumentNullException.ThrowIfNull(thread);
        var shown = new StringBuilder(Invariant($"thread {conversation} {thread.Root.Ts.Value}: the root and {thread.Replies.Count} {(thread.Replies.Count == 1 ? "reply" : "replies")}\n"));
        Line(shown, thread.Root, text);
        foreach (var reply in thread.Replies)
        {
            Line(shown, reply, text);
        }

        if (thread.Row is { } row)
        {
            _ = shown.AppendLine(Invariant($"row {row.Key}  {ClassWord(row.Class)}"));
        }

        return shown.ToString();
    }

    internal static string Window(GetConversationMessagesResponse window, bool text)
    {
        ArgumentNullException.ThrowIfNull(window);
        var shown = new StringBuilder(Invariant($"{window.Conversation}: {window.Lines.Count} {(window.Lines.Count == 1 ? "line" : "lines")}\n"));
        var placed = new HashSet<GapMarker>();
        foreach (var line in window.Lines)
        {
            foreach (var gap in window.Gaps.Where(g => g.Before == line.Ts && placed.Add(g)))
            {
                _ = shown.Append("  ").AppendLine(gap.Line());   // the hole sits just before the line it ends at
            }

            Line(shown, line, text);
        }

        foreach (var gap in window.Gaps.Where(placed.Add))
        {
            _ = shown.Append("  ").AppendLine(gap.Line());
        }

        return shown.ToString();
    }

    internal static string Search(string words, SearchMessagesResponse hits, bool text)
    {
        ArgumentNullException.ThrowIfNull(hits);
        var shown = new StringBuilder(Invariant($"search '{OneLine(words)}': {hits.Hits.Count} {(hits.Hits.Count == 1 ? "hit" : "hits")}\n"));
        foreach (var hit in hits.Hits)
        {
            _ = shown.Append("  ").Append(hit.Conversation ?? "?").Append(' ');
            Line(shown, hit, text, indent: false);
        }

        if (hits.Limited)
        {
            _ = shown.AppendLine("not searched in full");
        }

        return shown.ToString();
    }

    // one message line: ts, author (its name only for the owner), reply count, then the text on indented lines
    private static void Line(StringBuilder shown, MessageLine line, bool text, bool indent = true)
    {
        var author = text && line.AuthorName is { Length: > 0 } name ? Invariant($"{OneLine(name)} ({line.Author})") : line.Author;
        var replies = line.Replies > 0 ? Invariant($"  {line.Replies} {(line.Replies == 1 ? "reply" : "replies")}") : string.Empty;
        _ = shown.Append(indent ? "  " : string.Empty).Append(Invariant($"{line.Ts.Value}  {author}{replies}"));
        _ = text && line.Text.Length > 0
            ? shown.Append('\n').Append(Indent).AppendLine(Mrkdwn.ToDisplay(line.Text).ReplaceLineEndings("\n" + Indent))
            : shown.AppendLine();
    }

    // a row's text: shown characters only, on one line, at most 80 characters
    private static string OneLine(string raw)
    {
        var flat = Mrkdwn.ToDisplay(raw).ReplaceLineEndings(" ").Replace('\t', ' ');
        return flat.Length <= RowText ? flat : string.Concat(flat.AsSpan(0, RowText - 1), "…");
    }

    private static string Slug(MessageList list) => list switch
    {
        MessageList.NeedsReply => "needs-reply",
        MessageList.Unread => "unread",
        MessageList.Later => "later",
        MessageList.Drafts => "drafts",
        _ => list.ToString(),
    };

    private static string Word(ConversationKind kind) => kind switch
    {
        ConversationKind.Channel => "channel",
        ConversationKind.Private => "private",
        ConversationKind.Dm => "dm",
        ConversationKind.Mpim => "group dm",
        _ => kind.ToString(),
    };

    private static string ClassWord(MessageClass value) => value switch
    {
        MessageClass.DirectQuestion => "question",
        MessageClass.ReviewAsk => "review ask",
        MessageClass.Fyi => "fyi",
        MessageClass.None => "none",
        _ => value.ToString(),
    };

    private static string Time(DateTimeOffset at) => at.ToUniversalTime().ToString("yyyy-MM-dd HH:mm:ss'Z'", CultureInfo.InvariantCulture);

    private static string Invariant(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
}
