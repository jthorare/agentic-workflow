using Aw.Kernel;

namespace Aw.Sindri.Core.Setup;

/// <summary>The machine side of the pre-commit hook (cutover spec §6.2): where git says a repo's hook lives, the hook file itself, and the binary path to bake in. Aw.Scrub does the work; the Host binds it.</summary>
public interface IPreCommitGit
{
    /// <summary>The stable wrapper, ~/.local/bin/sindri, which every installed hook bakes in (never a stamped build directory, which pruning deletes).</summary>
    public string StableBin { get; }

    /// <summary>Reads a hook file.</summary>
    /// <param name="path">The hook's path.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The text, or null when there is no file.</returns>
    public ValueTask<string?> ReadHook(string path, CancellationToken cancellationToken);

    /// <summary>Resolves the hook path with 'git rev-parse --git-path hooks/pre-commit'.</summary>
    /// <param name="repo">The repo's folder; null is the current directory.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The location, or SND-SCRUB-004 when the folder is not a git repo.</returns>
    public ValueTask<Result<HookLocation>> HookPath(string? repo, CancellationToken cancellationToken);
}
