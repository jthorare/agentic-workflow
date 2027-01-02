using Aw.Kernel;
using Aw.Sindri.Contracts.Sessions;

namespace Aw.Sindri.Ui.Api;

internal partial interface ISindriApi
{
    /// <summary>POST /sindri/sessions/{provider}/{id}/model-pick: the agent and model that take a workflow step over once its turn ends.</summary>
    /// <param name="api">The base URL.</param>
    /// <param name="session">The step's session.</param>
    /// <param name="pick">The agent and model.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The session's pick now, the API's refusal (SND-MODEL-005, SND-AGENT-013), or SND-UI-002/003.</returns>
    public Task<Result<SessionModelPickView>> PickModel(Uri api, SessionKey session, ModelPickView pick, CancellationToken cancellationToken);

    /// <summary>DELETE /sindri/sessions/{provider}/{id}/model-pick: the step's agent goes on.</summary>
    /// <param name="api">The base URL.</param>
    /// <param name="session">The step's session.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The session's pick now, the API's refusal, or SND-UI-002/003.</returns>
    public Task<Result<SessionModelPickView>> CancelModelPick(Uri api, SessionKey session, CancellationToken cancellationToken);
}
