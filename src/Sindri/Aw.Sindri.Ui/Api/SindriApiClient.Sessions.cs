using Aw.Kernel;
using Aw.Kernel.Json;
using Aw.Sindri.Ui.Api.Sessions;

namespace Aw.Sindri.Ui.Api;

/// <summary>The session reads (<see cref="SindriApiClient"/>, continued; collector spec CA-1, CA-2) and focus send (CA-4, #3023). The live snapshot is not a view: no read-your-writes sequence is carried.</summary>
internal sealed partial class SindriApiClient
{
    /// <inheritdoc />
    public Task<Result<SessionList>> Sessions(Uri api, SessionQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        return Get<SessionList>(api, SessionRoutes.List(query), cancellationToken);
    }

    /// <inheritdoc />
    public Task<Result<SessionView>> Session(Uri api, string provider, string id, CancellationToken cancellationToken) =>
        Get<SessionView>(api, SessionRoutes.One(provider, id), cancellationToken);

    /// <inheritdoc />
    public Task<Result<SessionFocusResult>> FocusSession(Uri api, string provider, string id, SessionFocusBody request, CancellationToken cancellationToken) =>
        Call<SessionFocusResult>(api, HttpMethod.Post, SessionRoutes.Focus(provider, id), cancellationToken, new CallOptions(Content: AwJson.Serialize(request, Json)));
}
