using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Launches;

/// <summary>The proxy authenticates launches and tells the workflow when it could not check quota.</summary>
public interface ILaunchProxyFiles : ILaunchSecretVerifier
{
    /// <summary>Records that the proxy could not authorize this launch's quota reservation.</summary>
    /// <param name="launch">The launch whose request was refused.</param>
    public void MarkQuotaRefused(LaunchId launch);
}
