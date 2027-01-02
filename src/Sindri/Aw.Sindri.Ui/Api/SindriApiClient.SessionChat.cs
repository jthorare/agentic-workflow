using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Contracts.Sessions;
using Aw.Sindri.Ui.Api.Sessions;

namespace Aw.Sindri.Ui.Api;

internal sealed partial class SindriApiClient
{
    /// <inheritdoc />
    public Task<Result<SessionMessagesView>> GetSessionMessages(Uri api, SessionKey session, long? after, string? conversation, CancellationToken cancellationToken) =>
        Call<SessionMessagesView>(api, HttpMethod.Get, SessionRoutes.Messages(session.Provider, session.Id) + Since(after, conversation), cancellationToken);

    /// <inheritdoc />
    public Task<Result<SessionMessagesView>> GetOlderSessionMessages(Uri api, SessionKey session, long before, string conversation, CancellationToken cancellationToken) =>
        Call<SessionMessagesView>(api, HttpMethod.Get,
            SessionRoutes.Messages(session.Provider, session.Id) + string.Create(CultureInfo.InvariantCulture, $"?before={before}&conversation={Uri.EscapeDataString(conversation)}"), cancellationToken);

    /// <inheritdoc />
    public Task<Result<MateMessageResult>> MessageSession(Uri api, SessionKey session, MateMessageBody body, CancellationToken cancellationToken) =>
        Call<MateMessageResult>(api, HttpMethod.Post, SessionRoutes.Messages(session.Provider, session.Id), cancellationToken,
            new CallOptions(Content: Payload.From(body, Json)));

    // why: the conversation goes without a place too: a resumed agent has a new name for the same transcript, and only the computer knows that
    private static string Since(long? after, string? conversation)
    {
        if (conversation is null)
        {
            return string.Empty;
        }

        var named = "conversation=" + Uri.EscapeDataString(conversation);
        return after is { } place ? string.Create(CultureInfo.InvariantCulture, $"?after={place}&{named}") : "?" + named;
    }
}
