using Aw.Kernel;
using Aw.Sindri.Contracts.Boards;

namespace Aw.Sindri.Ui.Api;

/// <summary>The agents a person can pick.</summary>
internal partial interface ISindriApi
{
    /// <summary>GET /sindri/agent-choices: every agent with its models, and why one can't start. Each agent's list may take up to 10 s.</summary>
    /// <param name="api">The control plane.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The agents, or the error.</returns>
    public Task<Result<AgentChoicesView>> AgentChoices(Uri api, CancellationToken cancellationToken);
}
