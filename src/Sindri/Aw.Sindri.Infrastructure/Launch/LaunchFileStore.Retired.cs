using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>The hash of a lost launch, kept aside where 'Verify' doesn't accept it (issue 6385).</summary>
internal sealed partial class LaunchFileStore
{
    public void Retire(LaunchId launch)
    {
        var path = LaunchSecrets.PathFor(options.SecretsDirectory, launch);
        if (!File.Exists(path))
        {
            return;
        }

        var retired = RetiredPath(launch);
        File.Move(path, retired, overwrite: true);
        File.SetLastWriteTimeUtc(retired, DateTime.UtcNow);   // why: the sweep ages the file from the loss, not from the launch's start
    }

    public bool VerifyRetired(LaunchId launch, LaunchSecret secret) => Matches(RetiredPath(launch), secret);

    public bool Restore(LaunchId launch)
    {
        var retired = RetiredPath(launch);
        if (!File.Exists(retired))
        {
            return false;
        }

        File.Move(retired, LaunchSecrets.PathFor(options.SecretsDirectory, launch), overwrite: true);
        return true;
    }

    private string RetiredPath(LaunchId launch) => Path.Combine(options.SecretsDirectory, launch.Value + ".lost");
}
