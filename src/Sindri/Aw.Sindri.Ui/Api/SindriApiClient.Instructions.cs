using Aw.Kernel;
using Aw.Kernel.Json;
using Aw.Sindri.Ui.Api.Instructions;

namespace Aw.Sindri.Ui.Api;

/// <summary>The standing instructions' calls (<see cref="SindriApiClient"/>, continued).</summary>
internal sealed partial class SindriApiClient
{
    private const string InstructionsRoute = "/sindri/instructions";

    /// <inheritdoc />
    public Task<Result<StandingTextsView>> StandingInstructions(Uri api, string? board, CancellationToken cancellationToken) =>
        Get<StandingTextsView>(api, board is null ? InstructionsRoute : InstructionsRoute + "?board=" + Uri.EscapeDataString(board), cancellationToken);

    /// <inheritdoc />
    public Task<Result<StandingTextSaved>> SetStandingInstructions(Uri api, StandingTextBody body, CancellationToken cancellationToken) =>
        Call<StandingTextSaved>(api, HttpMethod.Post, InstructionsRoute, cancellationToken, new CallOptions(Content: AwJson.Serialize(body, Json)));
}
