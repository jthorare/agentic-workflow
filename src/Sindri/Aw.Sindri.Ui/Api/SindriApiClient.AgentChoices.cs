using Aw.Kernel;
using Aw.Sindri.Ui.Api.Boards;

namespace Aw.Sindri.Ui.Api;

/// <summary>The read of the agents a person can pick (<see cref="SindriApiClient"/>, continued).</summary>
internal sealed partial class SindriApiClient
{
    /// <inheritdoc />
    public Task<Result<AgentChoicesView>> AgentChoices(Uri api, CancellationToken cancellationToken) =>
        Get<AgentChoicesView>(api, "/sindri/agent-choices", cancellationToken, view: false);
}
