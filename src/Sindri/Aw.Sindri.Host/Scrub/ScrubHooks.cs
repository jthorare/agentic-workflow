using Aw.Kernel;
using Aw.Scrub;
using Aw.Sindri.Core.Setup;
using HookKind = Aw.Sindri.Core.Setup.HookKind;
using HookLocation = Aw.Sindri.Core.Setup.HookLocation;

namespace Aw.Sindri.Host.Scrub;

/// <summary>The pre-commit hook ports over Aw.Scrub, for onboarding and the doctor.</summary>
/// <param name="scrub">Reads and writes the hook.</param>
internal sealed class ScrubHooks(ScrubEngine scrub) : IPreCommitInstaller, IPreCommitGit
{
    public string StableBin => scrub.StableBin;

    public ValueTask<Result<string>> Install(string? repo, string bin, CancellationToken cancellationToken) => scrub.InstallHook(repo, bin, cancellationToken);

    public async ValueTask<HookKind> Kind(string repo, CancellationToken cancellationToken) =>
        await scrub.ReadHookKind(repo, cancellationToken).ConfigureAwait(false) switch
        {
            Aw.Scrub.HookKind.None => HookKind.None,
            Aw.Scrub.HookKind.V3 => HookKind.V3,
            Aw.Scrub.HookKind.V2 => HookKind.V2,
            Aw.Scrub.HookKind.V1 => HookKind.V1,
            Aw.Scrub.HookKind.Foreign => HookKind.Foreign,
            _ => HookKind.Foreign,
        };

    public ValueTask<string?> ReadHook(string path, CancellationToken cancellationToken) => ScrubEngine.ReadHook(path, cancellationToken);

    public async ValueTask<Result<HookLocation>> HookPath(string? repo, CancellationToken cancellationToken)
    {
        var where = await scrub.HookPath(repo, cancellationToken).ConfigureAwait(false);
        return where.IsError ? where.Error : new HookLocation(where.Value.Path, where.Value.InGitDir);
    }
}
