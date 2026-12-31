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

    /// <inheritdoc />
    public Task<Result<MateAskView[]>> ListMateAsks(Uri api, CancellationToken cancellationToken) =>
        Call<MateAskView[]>(api, HttpMethod.Get, BoardRoutes.MateAsks, cancellationToken);

    /// <inheritdoc />
    public Task<Result<MateAskView>> GetMateAsk(Uri api, string id, CancellationToken cancellationToken) =>
        Call<MateAskView>(api, HttpMethod.Get, BoardRoutes.MateAsk(id), cancellationToken);

    /// <inheritdoc />
    public Task<Result<MateAskView>> AnswerMateAsk(Uri api, string id, AnswerMateAskBody body, CancellationToken cancellationToken) =>
        Call<MateAskView>(api, HttpMethod.Post, BoardRoutes.MateAskAnswer(id), cancellationToken, new CallOptions(Content: AwJson.Serialize(body, Json)));

    /// <inheritdoc />
    public Task<Result<StandingInstructionsView>> GetStandingInstructions(Uri api, string? board, CancellationToken cancellationToken) =>
        Call<StandingInstructionsView>(api, HttpMethod.Get, BoardRoutes.InstructionsOf(board), cancellationToken);

    /// <inheritdoc />
    public Task<Result<SetStandingInstructionsResult>> SetStandingInstructions(
        Uri api,
        SetStandingInstructionsBody body,
        CancellationToken cancellationToken) =>
        Call<SetStandingInstructionsResult>(
            api,
            HttpMethod.Post,
            BoardRoutes.Instructions,
            cancellationToken,
            new CallOptions(Content: AwJson.Serialize(body, Json)));
}
