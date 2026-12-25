using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Setup;

namespace Aw.Sindri.Features.OnboardRepo;

/// <summary><see cref="IRepoHookStates"/> over the profile's repos: each repo's pre-commit file, classified by the installer, and whether it has a pre-push hook of its own.</summary>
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
            states.Add(new RepoHookState(entry.Name, entry.Path, await installer.Kind(entry.Path, cancellationToken).ConfigureAwait(false))
            {
                OwnPrePush = await OwnPrePush(entry.Path, cancellationToken).ConfigureAwait(false),
            });
        }

        return states;
    }

    // why: git keeps every hook in one folder, so the pre-push hook sits beside the pre-commit path git names.
    private async ValueTask<bool> OwnPrePush(string repo, CancellationToken cancellationToken)
    {
        var where = await git.HookPath(repo, cancellationToken).ConfigureAwait(false);
        if (where.IsError || Path.GetDirectoryName(where.Value.Path) is not { } hooks)
        {
            return false;
        }

        var text = await git.ReadHook(Path.Combine(hooks, "pre-push"), cancellationToken).ConfigureAwait(false);
        return text is not null && !text.Contains(RepoHookState.PrePushMarker, StringComparison.Ordinal);
    }
}
