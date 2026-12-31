using Aw.Kernel;
using Aw.Sindri.Contracts;
using Aw.Sindri.Contracts.Home;
using Aw.Sindri.Contracts.Routes;

namespace Aw.Sindri.Ui.Api;

/// <summary>The Home read (<see cref="SindriApiClient"/>, continued; home spec §8).</summary>
internal sealed partial class SindriApiClient
{
    /// <summary>The path of GET /sindri/home.</summary>
    internal const string HomePath = SindriRoutes.Home;

    /// <inheritdoc />
    public Task<Result<HomeView>> Home(Uri api, string? after, CancellationToken cancellationToken) =>
        Get<HomeView>(api, after is null ? HomePath : HomePath + "?after=" + Uri.EscapeDataString(after), cancellationToken, view: true);

    /// <inheritdoc />
    public Task<Result<HomeView>> HomeMinion(Uri api, string? after, CancellationToken cancellationToken) =>
        Get<HomeView>(api, HomePath + "?channel=minion" + (after is null ? string.Empty : "&after=" + Uri.EscapeDataString(after)), cancellationToken, view: true);

    /// <inheritdoc />
    public Task<Result<HomeRowOne>> HomeRow(Uri api, string id, CancellationToken cancellationToken) =>
        Get<HomeRowOne>(api, HomePath + "/rows/" + Uri.EscapeDataString(id), cancellationToken, view: true);

    /// <inheritdoc />
    public Task<Result<DecisionActedView>> ActOnDecision(Uri api, string id, DecisionActBody body, CancellationToken cancellationToken) =>
        Call<DecisionActedView>(api, HttpMethod.Post, HomePath + "/rows/" + Uri.EscapeDataString(id) + "/act", cancellationToken,
            new CallOptions(Content: Payload.From(body, Json)));
}
