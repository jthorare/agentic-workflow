using Aw.Kernel;
using Aw.Kernel.Data;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Messages;

namespace Aw.Sindri.Infrastructure.Messages;

/// <summary>The local read pointers of messages.db (messages spec §8.2): read_ts only; Slack's last_read_ts is the sync's. Nothing here touches the ledger.</summary>
internal sealed partial class SqliteMessagesStore
{
    public ValueTask<Result<int>> SetReadPointers(IReadOnlyList<ReadMark> marks, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(marks);
        return InTransaction<int>(async session =>
        {
            foreach (var mark in marks)
            {
                var moved = await Execute(session, new SqlStatement(MessagesSql.SetReadPointer, c => c.Bind("$c", mark.Conversation).Bind("$ts", mark.Ts.Value), "read pointer"),
                    cancellationToken).ConfigureAwait(false);
                if (moved.IsError || moved.Value == 0)
                {
                    return moved.IsError ? moved.Error : Unknown(mark.Conversation);   // the transaction rolls back: no pointer moves
                }
            }

            return Results.Success(marks.Count);
        }, cancellationToken);
    }

    public ValueTask<Result<MessageTs>> MarkUnreadFrom(string conversation, MessageTs ts, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(conversation);
        return InTransaction<MessageTs>(async session =>
        {
            var moved = await Translated(SqliteQueries.List(session, new SqlStatement(MessagesSql.MarkUnreadFrom, c => c.Bind("$c", conversation).Bind("$ts", ts.Value), "read pointer"),
                TextMapper.Instance, cancellationToken)).ConfigureAwait(false);
            if (moved.IsError)
            {
                return moved.Error;
            }

            return moved.Value.Count == 0 ? Unknown(conversation) : Results.Success(new MessageTs(moved.Value[0]));
        }, cancellationToken);
    }

    private static Error Unknown(string conversation) =>
        SindriErrors.MessagesConversationUnknown.With($"Conversation {conversation} is not in messages.db; 'sindri messages conversations' lists the ones it holds.");
}
