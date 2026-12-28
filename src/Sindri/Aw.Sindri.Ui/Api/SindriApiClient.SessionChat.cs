using System.Globalization;
using Aw.Kernel;
using Aw.Kernel.Json;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.Api.Sessions;

namespace Aw.Sindri.Ui.Api;

internal sealed partial class SindriApiClient
{
    /// <inheritdoc />
    public Task<Result<SessionMessagesView>> GetSessionMessages(Uri api, string provider, string id, long? after, string? conversation, CancellationToken cancellationToken) =>
        Call<SessionMessagesView>(api, HttpMethod.Get, SessionRoutes.Messages(provider, id) + (after is { } place && conversation is not null
            ? string.Create(CultureInfo.InvariantCulture, $"?after={place}&conversation={Uri.EscapeDataString(conversation)}") : string.Empty), cancellationToken);

    /// <inheritdoc />
    public Task<Result<SessionMessagesView>> GetOlderSessionMessages(Uri api, string provider, string id, long before, string conversation, CancellationToken cancellationToken) =>
        Call<SessionMessagesView>(api, HttpMethod.Get,
            SessionRoutes.Messages(provider, id) + string.Create(CultureInfo.InvariantCulture, $"?before={before}&conversation={Uri.EscapeDataString(conversation)}"), cancellationToken);

    /// <inheritdoc />
    public Task<Result<MateMessageResult>> MessageSession(Uri api, string provider, string id, MateMessageBody body, CancellationToken cancellationToken) =>
        Call<MateMessageResult>(api, HttpMethod.Post, SessionRoutes.Messages(provider, id), cancellationToken, new CallOptions(Content: AwJson.Serialize(body, Json)));
}
