using System.Security.Cryptography;
using System.Text;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launches;

namespace Aw.Sindri.Infrastructure.Launch;

internal sealed partial class LaunchFileStore
{
    public Result<Unit> Verify(LaunchId launch, LaunchSecret secret) => Matches(LaunchSecrets.PathFor(options.SecretsDirectory, launch), secret)
        ? Unit.Value
        : SindriErrors.AuthLaunchSecret.With("the launch secret doesn't match an open launch");

    private static bool Matches(string path, LaunchSecret secret)
    {
        if (string.IsNullOrEmpty(secret.Value))
        {
            return false;
        }

        try
        {
            return File.Exists(path)
                && CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(File.ReadAllText(path).Trim()),
                    Encoding.UTF8.GetBytes(LaunchSecrets.Hash(secret.Value)));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    public bool IsOpen(LaunchId launch) => File.Exists(LaunchSecrets.PathFor(options.SecretsDirectory, launch));
}
