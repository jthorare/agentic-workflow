using Aw.Kernel;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Contracts.Sessions;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.SessionPage;

/// <summary>One session's conversation through Sindri's chat routes (issue 7040).</summary>
/// <param name="api">Sindri on the computer.</param>
/// <param name="address">Where the forward listens now.</param>
/// <param name="target">The session.</param>
internal sealed class RemoteSessionSource(SindriApiClient api, Func<Uri> address, WallTarget target) : ISessionSource
{
    private readonly SessionKey _key = new(target.Provider, target.Id);

    /// <inheritdoc />
    public async Task<Result<SessionRead>> Read(long? after, string? conversation, CancellationToken cancellationToken)
    {
        var read = await api.GetSessionMessages(address(), _key, after, conversation, cancellationToken).ConfigureAwait(false);
        if (!read.IsError)
        {
            return new SessionRead(Chat(read.Value), read.Value.CanSend);
        }

        // why: a phone is refused a route that the computer's Sindri doesn't list, also one it doesn't have yet
        return read.Error.IsNotFound() || string.Equals(read.Error.Code, "SND-AUTH-002", StringComparison.Ordinal)
            ? new SessionRead(new MateMessagesView(Conversation: null, "unknown", []), CanSend: false, SessionWords.NotOpen)
            : read.Error;
    }

    /// <inheritdoc />
    public async Task<Result<MateMessagesView>> ReadOlder(long before, string conversation, CancellationToken cancellationToken)
    {
        var read = await api.GetOlderSessionMessages(address(), _key, before, conversation, cancellationToken).ConfigureAwait(false);
        return read.IsError ? read.Error : Chat(read.Value);
    }

    /// <inheritdoc />
    public Task<Result<MateMessageResult>> Send(MateMessageBody body, CancellationToken cancellationToken) =>
        api.MessageSession(address(), _key, body, cancellationToken);

    private static MateMessagesView Chat(SessionMessagesView view) =>
        new(view.Conversation, view.State, view.Messages, view.Earlier, view.More, view.Continues, view.Before);
}
