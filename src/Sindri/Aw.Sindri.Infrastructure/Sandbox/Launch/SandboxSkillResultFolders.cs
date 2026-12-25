using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Infrastructure.Sandbox.Launch;

/// <summary>The result folders of a launch, from the same state directory and origin remote the sandbox computes AW_DIR with.</summary>
/// <param name="inputs">The box's facts and the repo's origin.</param>
internal sealed class SandboxSkillResultFolders(ISandboxLaunchInputs inputs) : ISkillResultFolders
{
    /// <inheritdoc/>
    public async ValueTask<IReadOnlyList<string>> For(string repoPath, string workFolder, string runDirectory, CancellationToken cancellationToken)
    {
        var slug = SkillLaunchEnv.RepoSlugOf(await inputs.OriginRemote(repoPath, cancellationToken).ConfigureAwait(false), repoPath);
        return SkillLaunchEnv.ResultFoldersOf(workFolder, runDirectory, inputs.Host().StateDir, slug);
    }
}
