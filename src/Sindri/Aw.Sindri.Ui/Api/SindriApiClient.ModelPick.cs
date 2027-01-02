using Aw.Kernel;
using Aw.Kernel.Json;
using Aw.Sindri.Ui.Api.Sessions;

namespace Aw.Sindri.Ui.Api;

internal sealed partial class SindriApiClient
{
    /// <inheritdoc />
    public Task<Result<SessionModelPickView>> PickModel(Uri api, SessionKey session, ModelPickView pick, CancellationToken cancellationToken) =>
        Call<SessionModelPickView>(api, HttpMethod.Post, SessionRoutes.ModelPick(session.Provider, session.Id), cancellationToken,
            new CallOptions(Content: AwJson.Serialize(pick, Json)));

    /// <inheritdoc />
    public Task<Result<SessionModelPickView>> CancelModelPick(Uri api, SessionKey session, CancellationToken cancellationToken) =>
        Call<SessionModelPickView>(api, HttpMethod.Delete, SessionRoutes.ModelPick(session.Provider, session.Id), cancellationToken);
}
