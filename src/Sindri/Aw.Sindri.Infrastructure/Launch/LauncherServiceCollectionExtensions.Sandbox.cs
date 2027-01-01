using Aw.Kernel;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Sandbox;
using Aw.Sindri.Core.Sandbox.Plan;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Sindri.Infrastructure.Launch;

internal static partial class LauncherServiceCollectionExtensions
{
    private static CompositeAgentTrust AgentTrust(Func<string, string?> environment) =>
        new(
            new ClaudeCodeTrust(ClaudeCodeTrust.PathFor(environment)),
            new AntigravityTrust(AntigravityTrust.PathFor(environment)));

    private static Func<LaunchId, CancellationToken, ValueTask> LaunchEndLive(IServiceProvider sp) => async (launch, cancellationToken) =>
    {
        var scope = sp.CreateAsyncScope();
        try
        {
            await scope.ServiceProvider.GetRequiredService<LaunchStopEnd>().EndIfLive(launch, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            await scope.DisposeAsync().ConfigureAwait(false);
        }
    };

    internal static Func<string, CancellationToken, ValueTask<SandboxMode>> SandboxModeFor(IServiceProvider sp) => async (repoPath, ct) =>
    {
        var latest = await sp.GetRequiredService<IApprovedProfile>().Latest(ct).ConfigureAwait(false);
        if (latest.IsError || latest.Value?.Profile is not { } profile)
        {
            return SandboxDefaults.Mode;
        }

        var repoName = profile.Repos?.FirstOrDefault(r => string.Equals(r.Path.TrimEnd('/'), repoPath.TrimEnd('/'), StringComparison.Ordinal))?.Name
            ?? Path.GetFileName(repoPath.TrimEnd('/'));
        return SandboxModeResolver.For(profile.Sandbox, repoName);
    };

    private static Func<CancellationToken, ValueTask<long>> LeastFreeMemory(IServiceProvider sp) => async ct =>
    {
        var latest = await sp.GetRequiredService<IApprovedProfile>().Latest(ct).ConfigureAwait(false);
        var text = (latest.IsError ? null : latest.Value?.Profile.Workflow?.Agent)?.MinFreeMemory;
        // 2 GiB, low on purpose: a higher number would be a limit on agents again
        return string.Equals(text, "0", StringComparison.Ordinal) ? 0 : SandboxUnits.TryParseSize(text, out var bytes) ? bytes : 2L * 1024 * 1024 * 1024;
    };

    // the agents this computer may use; a profile that can't be read refuses the start, as it hides the list
    private static Func<AgentId, CancellationToken, ValueTask<Error?>> NotUsable(IServiceProvider sp) => async (agent, ct) =>
    {
        var latest = await sp.GetRequiredService<IApprovedProfile>().Latest(ct).ConfigureAwait(false);
        return latest.IsError ? latest.Error : AgentUse.Refusal(latest.Value?.Profile, agent);
    };
}
