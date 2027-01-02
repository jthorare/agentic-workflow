using Aw.Kernel;
using Aw.Kernel.Json;
using Aw.Sindri.Ui.Api.Quota;

namespace Aw.Sindri.Ui.Api;

internal sealed partial class SindriApiClient
{
    /// <inheritdoc />
    public Task<Result<ExtraUsageListView>> ExtraUsage(Uri api, CancellationToken cancellationToken) =>
        Get<ExtraUsageListView>(api, "/sindri/quota/extra-usage", cancellationToken);

    /// <inheritdoc />
    public Task<Result<ExtraUsageView>> DecideExtraUsage(Uri api, ExtraUsageDecisionBody decision, CancellationToken cancellationToken) =>
        Call<ExtraUsageView>(api, HttpMethod.Post, "/sindri/quota/extra-usage-decision", cancellationToken,
            new CallOptions(Content: AwJson.Serialize(decision, Json)));
}
