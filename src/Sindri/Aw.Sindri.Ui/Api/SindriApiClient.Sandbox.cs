using Aw.Kernel;
using Aw.Sindri.Contracts.Routes;
using Aw.Sindri.Contracts.Sandbox;

namespace Aw.Sindri.Ui.Api;

/// <summary>The sandbox's reads and write (<see cref="SindriApiClient"/>, continued).</summary>
internal sealed partial class SindriApiClient
{
    /// <inheritdoc />
    public Task<Result<SandboxStatusView>> SandboxStatus(Uri api, CancellationToken cancellationToken) =>
        Get<SandboxStatusView>(api, SindriRoutes.SandboxStatus, cancellationToken);

    /// <inheritdoc />
    public Task<Result<SandboxCheckView>> SandboxCheck(Uri api, CancellationToken cancellationToken) =>
        Get<SandboxCheckView>(api, SindriRoutes.SandboxCheck, cancellationToken);

    /// <inheritdoc />
    public Task<Result<DenialsView>> SandboxDenials(Uri api, string item, CancellationToken cancellationToken) =>
        Get<DenialsView>(api, $"/sindri/sandbox/denials?item={Uri.EscapeDataString(item)}", cancellationToken);

    /// <inheritdoc />
    public Task<Result<AllowView>> SandboxAllow(Uri api, AllowRequest request, CancellationToken cancellationToken) =>
        Call<AllowView>(api, HttpMethod.Post, SindriRoutes.SandboxAllow, cancellationToken, new CallOptions(Content: Payload.From(request, Json)));
}
