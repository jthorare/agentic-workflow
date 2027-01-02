using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Redaction;

namespace Aw.Scrub;

/// <summary>The secret scan and the pre-commit hook over one way of running git. It holds no state, so one instance serves a whole process.</summary>
public sealed class ScrubEngine
{
    private readonly GitPreCommit _git;
    private readonly PreCommitInstaller _installer;
    private readonly PushedScan _pushed;

    /// <summary>Makes the engine.</summary>
    /// <param name="git">Runs git.</param>
    public ScrubEngine(ScrubGitRunner git)
    {
        ArgumentNullException.ThrowIfNull(git);
        var redactor = Redactor.Default;
        var finder = new RedactingSecretFinder(redactor);
        _git = new GitPreCommit(git);
        _installer = new PreCommitInstaller(_git);
        _pushed = new PushedScan(new GitOutgoingCommits(git), new GitDiffContent(git), finder, redactor);
        Service = new ScrubService(redactor, finder, _git, _installer, _pushed);
    }

    /// <summary>Gets the 'sindri scrub' use case.</summary>
    public IService<ScrubRequest, ScrubResponse> Service { get; }

    /// <summary>Gets the stable wrapper, ~/.local/bin/sindri, which every installed hook bakes in (never a stamped build directory, which pruning deletes).</summary>
    public string StableBin => _git.StableBin;

    /// <summary>Scans the commits a push of <paramref name="sha"/> would send to origin.</summary>
    /// <param name="checkout">A folder of the repository.</param>
    /// <param name="sha">The commit being pushed.</param>
    /// <param name="remoteSha">What the remote branch points at now, or null for a new branch.</param>
    /// <param name="cancellationToken">Cancels the scan.</param>
    /// <returns>Success, SND-SCRUB-007 with the places of likely secrets, or SND-SCRUB-008 when a commit can't be listed or read.</returns>
    public ValueTask<Result<Unit>> ScanPush(string checkout, string sha, string? remoteSha, CancellationToken cancellationToken) =>
        _pushed.Outgoing(checkout, sha, remoteSha, cancellationToken);

    /// <summary>Writes the v3 pre-commit hook where git says, replacing a TS hook and refusing anyone else's.</summary>
    /// <param name="repo">The repo's folder; null is the current directory.</param>
    /// <param name="bin">The path baked into the hook.</param>
    /// <param name="cancellationToken">Cancels the install.</param>
    /// <returns>The hook file written, SND-SCRUB-003 for a foreign hook, or SND-SCRUB-004 outside a repo.</returns>
    public ValueTask<Result<string>> InstallHook(string? repo, string bin, CancellationToken cancellationToken) =>
        _installer.Install(repo, bin, cancellationToken);

    /// <summary>Classifies the repo's pre-commit file.</summary>
    /// <param name="repo">The repo's folder.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The kind; a folder that is not a git repo reads as <see cref="HookKind.None"/>.</returns>
    public ValueTask<HookKind> ReadHookKind(string repo, CancellationToken cancellationToken) => _installer.Kind(repo, cancellationToken);

    /// <summary>Resolves the hook path with 'git rev-parse --git-path hooks/pre-commit'.</summary>
    /// <param name="repo">The repo's folder; null is the current directory.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The location, or SND-SCRUB-004 when the folder is not a git repo.</returns>
    public ValueTask<Result<HookLocation>> HookPath(string? repo, CancellationToken cancellationToken) => _git.HookPath(repo, cancellationToken);

    /// <summary>Reads a hook file.</summary>
    /// <param name="path">The hook's path.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The text, or null when there is no file.</returns>
    public static ValueTask<string?> ReadHook(string path, CancellationToken cancellationToken) => GitPreCommit.ReadHook(path, cancellationToken);
}
