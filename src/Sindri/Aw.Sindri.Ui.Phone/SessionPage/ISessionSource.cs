using Aw.Kernel;
using Aw.Sindri.Contracts.Boards;

namespace Aw.Sindri.Ui.Phone.SessionPage;

/// <summary>Port: one agent session's conversation on the computer. The answers have the shapes of the Mate's.</summary>
internal interface ISessionSource
{
    /// <summary>Reads what came after a place.</summary>
    /// <param name="after">The place, or null for the newest messages.</param>
    /// <param name="conversation">The conversation the place is in, or null.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The messages, and whether a message can be sent.</returns>
    public Task<Result<SessionRead>> Read(long? after, string? conversation, CancellationToken cancellationToken);

    /// <summary>Reads the messages before a place.</summary>
    /// <param name="before">The place.</param>
    /// <param name="conversation">The conversation it is in.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The messages.</returns>
    public Task<Result<MateMessagesView>> ReadOlder(long before, string conversation, CancellationToken cancellationToken);

    /// <summary>Sends one message. The same id a second time is never typed twice.</summary>
    /// <param name="body">The message.</param>
    /// <param name="cancellationToken">Cancels the wait.</param>
    /// <returns>What became of it.</returns>
    public Task<Result<MateMessageResult>> Send(MateMessageBody body, CancellationToken cancellationToken);
}
