using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Worktrees;
using Aw.Sindri.Infrastructure.Workflow;
using Aw.Sindri.Infrastructure.Worktrees;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>
/// The launch's worktrees (<see cref="ILaunchWorktrees"/>): the live profile's 'worktrees.strategy' picks git or clove for each call, a ref becomes its 40-hex commit through git, and the
/// worktree root is resolved on the host from '$AW_WORKTREE_ROOT', the profile and the home folder (<see cref="WorktreeRoots"/>).
/// </summary>
/// <param name="git">The 'git worktree' adapter, the default strategy.</param>
/// <param name="clove">The clove adapter.</param>
/// <param name="settings">Reads the live profile's 'worktrees:' block (null when absent or unreadable).</param>
/// <param name="environment">Reads one environment variable (AW_WORKTREE_ROOT, HOME).</param>
internal sealed class LaunchWorktrees(IWorktrees git, IWorktrees clove, Func<CancellationToken, ValueTask<WorktreeSettings?>> settings, Func<string, string?> environment) : ILaunchWorktrees
{
    /// <summary>The git-only adapter a launcher without a profile uses (tests, the default parts).</summary>
    /// <returns>The adapter.</returns>
    internal static LaunchWorktrees Git()
    {
        var git = new GitWorktrees();
        return new LaunchWorktrees(git, git, static _ => ValueTask.FromResult<WorktreeSettings?>(null), Environment.GetEnvironmentVariable);
    }

    public async ValueTask<string> Strategy(CancellationToken cancellationToken) =>
        WorktreeSettings.UsesClove(await settings(cancellationToken).ConfigureAwait(false)) ? WorktreeSettings.Clove : WorktreeSettings.GitWorktree;

    public async ValueTask<Result<WorktreeCheckout>> Ensure(WorktreeRequest request, CancellationToken cancellationToken) =>
        await (await Pick(cancellationToken).ConfigureAwait(false)).Create(request, cancellationToken).ConfigureAwait(false);

    public async ValueTask<Result<string>> BaseOf(string repoRoot, string reference, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(repoRoot);
        ArgumentNullException.ThrowIfNull(reference);
        if (!Path.IsPathRooted(repoRoot) || string.IsNullOrWhiteSpace(reference) || reference.StartsWith('-') || reference.Any(c => char.IsWhiteSpace(c) || char.IsControl(c)))
        {
            return SindriErrors.WorktreeInvalid.With("the repo must be an absolute path and the ref a name without spaces that does not start with '-'");
        }

        var tip = await GitProcess.Run(repoRoot, ["rev-parse", "--verify", "--quiet", reference + "^{commit}"], cancellationToken).ConfigureAwait(false);
        if (tip.Exit == 0 && tip.Output.Length == 40)
        {
            return tip.Output;
        }

        // '--verify --quiet' answers 1 for a name it doesn't know. Any other exit is git itself failing (no git, no repo, no answer in time) and says nothing about the ref.
        return tip.Exit is 0 or 1
            ? SindriErrors.WorktreeBaseUnknown.With($"{reference} is not a commit of {repoRoot} (nothing is fetched)")
            : SindriErrors.WorktreeGitFailed.With($"{reference} can't be looked up in {repoRoot}: {(tip.Error.Trim() is { Length: > 0 } reason ? reason : "exit " + tip.Exit.ToString(CultureInfo.InvariantCulture))}");
    }

    public async ValueTask<Result<Unit>> Remove(string path, CancellationToken cancellationToken) =>
        await (await Pick(cancellationToken).ConfigureAwait(false)).Remove(path, cancellationToken).ConfigureAwait(false);

    public async ValueTask<Result<string>> Root(string repoRoot, CancellationToken cancellationToken)
    {
        var profile = await settings(cancellationToken).ConfigureAwait(false);
        var home = environment("HOME") is { Length: > 0 } set ? set : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return WorktreeRoots.Resolve(repoRoot, environment(WorktreeRoots.Variable), profile?.Root, home);
    }

    private async ValueTask<IWorktrees> Pick(CancellationToken cancellationToken) =>
        WorktreeSettings.UsesClove(await settings(cancellationToken).ConfigureAwait(false)) ? clove : git;
}
