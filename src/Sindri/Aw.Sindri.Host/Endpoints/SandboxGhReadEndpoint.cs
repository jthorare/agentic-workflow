using SandboxGhReadResponse = Aw.Sindri.Contracts.Sandbox.Http.SandboxGhReadResponse;
using Aw.Sindri.Contracts.Routes;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Host.Sandbox;
using SandboxGhReadBody = Aw.Sindri.Contracts.Sandbox.Http.SandboxGhReadBody;

namespace Aw.Sindri.Host.Endpoints;

/// <summary>
/// POST /sindri/sandbox/gh-read: executes strictly allowlisted read-only `gh` commands on the host for a verified sandbox launch
/// (proven by X-Sindri-Launch + X-Sindri-Launch-Secret) so non-push workflow Steps can read public and private GitHub repos without
/// any GitHub token ever entering the sandbox.
/// </summary>
internal static class SandboxGhReadEndpoint
{
    internal static RouteGroupBuilder MapSandboxGhRead(this RouteGroupBuilder group)
    {
        _ = group.MapPost("/sandbox/gh-read", static async (
            SandboxGhReadBody body,
            HttpRequest http,
            IService<SandboxGhReadRequest, SandboxGhReadResponse> service,
            CancellationToken ct) =>
        {
            var launchHeader = http.Headers[SindriHeaders.Launch].ToString();
            var secretHeader = http.Headers[SindriHeaders.LaunchSecret].ToString();
            if (string.IsNullOrWhiteSpace(launchHeader) || string.IsNullOrWhiteSpace(secretHeader))
            {
                return Kernel.Results.Failure<SandboxGhReadResponse>(SindriErrors.AuthRefused.With("sandbox gh-read requires X-Sindri-Launch and X-Sindri-Launch-Secret")).ToHttpResult();
            }

            var launch = LaunchRoute.Launch(launchHeader);
            return launch.IsError
                ? launch.ToHttpResult()
                : (await service.Handle(new SandboxGhReadRequest(launch.Value, new LaunchSecret(secretHeader), body.Args ?? [], body.WorkingDirectory), ct).ConfigureAwait(false)).ToHttpResult();
        });
        return group;
    }
}
