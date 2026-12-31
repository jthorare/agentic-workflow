using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Sandbox;

namespace Aw.Sindri.Host.Sandbox;

internal sealed class LaunchSandboxContext(ILaunchSecretVerifier verifier) : ILaunchSandboxContext
{
    public bool Matches(LaunchId launch, string secret) => verifier.Verify(launch, new LaunchSecret(secret)).IsSuccess;
}
