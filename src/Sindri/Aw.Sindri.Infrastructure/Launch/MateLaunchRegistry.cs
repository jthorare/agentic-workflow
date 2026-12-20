using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Mate;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>
/// The one Mate launch (<see cref="IMateLaunch"/>): the secret is kept in memory for the forwarder, and its hash is written to the launch secrets folder, where <see cref="LaunchFileStore"/> checks it.
/// The secret's own file (the one a launched session reads once) is deleted at once: nothing reads a Mate secret from disk, and the Mate session never receives it.
/// </summary>
/// <param name="options">Where the launch files live.</param>
internal sealed class MateLaunchRegistry(LauncherOptions options) : IMateLaunch
{
    private readonly Lock _gate = new();
    private MateCredentials? _current;

    public MateCredentials? Current
    {
        get
        {
            lock (_gate)
            {
                return _current;
            }
        }
    }

    public bool IsCurrent(LaunchId launch)
    {
        lock (_gate)
        {
            return _current is { } current && current.Launch == launch;
        }
    }

    public Result<MateCredentials> Mint()
    {
        lock (_gate)
        {
            if (_current is { } previous)
            {
                LaunchSecrets.Delete(options.SecretsDirectory, previous.Launch);
                _current = null;
            }

            var launch = LaunchId.For(Guid.NewGuid());
            var secret = LaunchSecrets.Mint();
            try
            {
                LaunchSecrets.Write(options.SecretsDirectory, launch, secret);
                _ = OwnerOnly.TryDelete(LaunchSecrets.SecretPathFor(options.SecretsDirectory, launch));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                LaunchSecrets.Delete(options.SecretsDirectory, launch);   // why: the hash may be written while the secret file failed
                return SindriErrors.MateStartFailed.With("the Mate launch secret could not be stored: " + e.Message);
            }

            _current = new MateCredentials(launch, new LaunchSecret(secret));
            return _current;
        }
    }

    public void Forget()
    {
        lock (_gate)
        {
            if (_current is { } current)
            {
                LaunchSecrets.Delete(options.SecretsDirectory, current.Launch);
                _current = null;
            }
        }
    }
}
