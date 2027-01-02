using Aw.Kernel;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Launches;

/// <summary>Read-only launch proof. Only an active hash can authenticate a secret.</summary>
public interface ILaunchSecretVerifier
{
    /// <summary>Checks a call's secret against the launch's stored hash (a constant-time compare).</summary>
    /// <param name="launch">The launch.</param>
    /// <param name="secret">The secret the call carried.</param>
    /// <returns>Success, or SND-AUTH-003 when the launch has no stored hash (never launched, or ended) or the secret doesn't match.</returns>
    public Result<Unit> Verify(LaunchId launch, LaunchSecret secret);

    /// <summary>Whether the active launch proof exists. A retired hash or leftover log does not count.</summary>
    /// <param name="launch">The launch.</param>
    /// <returns>True while it is open.</returns>
    public bool IsOpen(LaunchId launch) => false;
}
