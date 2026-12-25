using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Setup;

namespace Aw.Sindri.Features.OnboardRepo;

/// <summary><see cref="IRepoHookStates"/> over the profile's repos: each repo's pre-commit file, classified by the installer, whether it has a pre-push hook of its own, and whether that hook runs the secret scan.</summary>
/// <param name="approvals">The profile.</param>
/// <param name="installer">Classifies a repo's hook.</param>
/// <param name="git">Where git says the hooks are, and their text.</param>
internal sealed class RepoHookStates(IApprovedProfile approvals, IPreCommitInstaller installer, IPreCommitGit git) : IRepoHookStates
{
    public async ValueTask<IReadOnlyList<RepoHookState>> Read(CancellationToken cancellationToken)
    {
        if (await approvals.Latest(cancellationToken).ConfigureAwait(false) is not { IsSuccess: true, Value: { } approved })
        {
            return [];
        }

        List<RepoHookState> states = [];
        foreach (var entry in approved.Profile.Repos ?? [])
        {
            var push = await OwnPrePush(entry.Path, cancellationToken).ConfigureAwait(false);
            states.Add(new RepoHookState(entry.Name, entry.Path, await installer.Kind(entry.Path, cancellationToken).ConfigureAwait(false))
            {
                OwnPrePush = push is not null,
                OwnPrePushScans = push is not null && Scans(push),
            });
        }

        return states;
    }

    // The text of the repo's own pre-push hook; null when there is none or it is the one Sindri writes.
    // why: git keeps every hook in one folder, so the pre-push hook sits beside the pre-commit path git names.
    private async ValueTask<string?> OwnPrePush(string repo, CancellationToken cancellationToken)
    {
        var where = await git.HookPath(repo, cancellationToken).ConfigureAwait(false);
        if (where.IsError || Path.GetDirectoryName(where.Value.Path) is not { } hooks)
        {
            return null;
        }

        var text = await git.ReadHook(Path.Combine(hooks, "pre-push"), cancellationToken).ConfigureAwait(false);
        return text is not null && !text.Contains(RepoHookState.PrePushMarker, StringComparison.Ordinal) ? text : null;
    }

    // why: a comment that names the scan runs nothing, so only a line that is not a comment counts.
    private static bool Scans(string hook) =>
        hook.Split('\n').Any(static line => !line.TrimStart().StartsWith('#') && line.Contains(RepoHookState.PrePushScan, StringComparison.Ordinal));
}
