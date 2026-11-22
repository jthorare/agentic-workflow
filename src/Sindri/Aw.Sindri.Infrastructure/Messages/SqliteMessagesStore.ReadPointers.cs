using Aw.Kernel;
using Aw.Sindri.Core.Messages;

namespace Aw.Sindri.Infrastructure.Messages;

/// <summary>The local read pointers of messages.db (messages spec §8.2): read_ts only; Slack's last_read_ts is the sync's.</summary>
internal sealed partial class SqliteMessagesStore
{
    public ValueTask<Result<int>> SetReadPointers(IReadOnlyList<ReadMark> marks, CancellationToken cancellationToken) =>
        throw new NotSupportedException("SetReadPointers is not built yet: messages spec §14 phase M1h");

    public ValueTask<Result<MessageTs>> MarkUnreadFrom(string conversation, MessageTs ts, CancellationToken cancellationToken) =>
        throw new NotSupportedException("MarkUnreadFrom is not built yet: messages spec §14 phase M1h");
}
