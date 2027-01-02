using Aw.Scrub;
using Aw.Sindri.Core.Checks;
using Aw.Sindri.Core.Setup;

namespace Aw.Sindri.Host.Scrub;

/// <summary>Binds Aw.Scrub to Sindri's ports.</summary>
internal static class ScrubServiceCollectionExtensions
{
    /// <summary>Registers the scan, the hook ports and the branch read over <paramref name="git"/>.</summary>
    /// <param name="services">The service collection.</param>
    /// <param name="git">Runs git; Composition passes Infrastructure's hardened runner.</param>
    /// <returns>The same collection.</returns>
    internal static IServiceCollection AddScrub(this IServiceCollection services, ScrubGitRunner git) => services
        .AddSingleton(git)
        .AddSingleton<ScrubEngine>()
        .AddSingleton<ScrubHooks>()
        .AddSingleton<IPreCommitInstaller>(static sp => sp.GetRequiredService<ScrubHooks>())
        .AddSingleton<IPreCommitGit>(static sp => sp.GetRequiredService<ScrubHooks>())
        .AddSingleton<IPushScan, ScrubPushScan>()
        .AddSingleton<IBranchChanges, GitBranchChangesAdapter>();
}
