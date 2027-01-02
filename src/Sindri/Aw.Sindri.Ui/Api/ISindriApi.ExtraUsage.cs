using Aw.Kernel;
using Aw.Sindri.Contracts.Quota;

namespace Aw.Sindri.Ui.Api;

internal partial interface ISindriApi
{
    /// <summary>GET /sindri/quota/extra-usage: the open launches whose next request doesn't fit the daily cap.</summary>
    /// <param name="api">The base URL.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The launches, the API's refusal, or SND-UI-002/003.</returns>
    public Task<Result<ExtraUsageListView>> ExtraUsage(Uri api, CancellationToken cancellationToken);

    /// <summary>POST /sindri/quota/extra-usage-decision: pause the launch, give its work to another agent, or let one request pass the cap.</summary>
    /// <param name="api">The base URL.</param>
    /// <param name="decision">The answer.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The launch now, the API's refusal (SND-QUOTA-004, SND-MODEL-005, SND-CLI-003), or SND-UI-002/003.</returns>
    public Task<Result<ExtraUsageView>> DecideExtraUsage(Uri api, ExtraUsageDecisionBody decision, CancellationToken cancellationToken);
}
