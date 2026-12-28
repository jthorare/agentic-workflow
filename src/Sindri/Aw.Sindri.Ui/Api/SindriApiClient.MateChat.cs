using System.Globalization;
using Aw.Kernel;
using Aw.Kernel.Json;
using Aw.Sindri.Ui.Api.Boards;

namespace Aw.Sindri.Ui.Api;

internal sealed partial class SindriApiClient
{
    /// <inheritdoc />
    public Task<Result<MateMessagesView>> GetMateMessages(Uri api, long? after, string? conversation, CancellationToken cancellationToken) =>
        Call<MateMessagesView>(api, HttpMethod.Get, BoardRoutes.MateMessages + (after is { } place && conversation is not null
            ? string.Create(CultureInfo.InvariantCulture, $"?after={place}&conversation={Uri.EscapeDataString(conversation)}") : string.Empty), cancellationToken);

    /// <inheritdoc />
    public Task<Result<MateMessagesView>> GetOlderMateMessages(Uri api, long before, string conversation, CancellationToken cancellationToken) =>
        Call<MateMessagesView>(api, HttpMethod.Get, BoardRoutes.MateMessages + string.Create(CultureInfo.InvariantCulture, $"?before={before}&conversation={Uri.EscapeDataString(conversation)}"), cancellationToken);

    /// <inheritdoc />
    public Task<Result<MateMessageResult>> MessageMate(Uri api, MateMessageBody body, CancellationToken cancellationToken) =>
        Call<MateMessageResult>(api, HttpMethod.Post, BoardRoutes.MateMessages, cancellationToken, new CallOptions(Content: AwJson.Serialize(body, Json)));
}
