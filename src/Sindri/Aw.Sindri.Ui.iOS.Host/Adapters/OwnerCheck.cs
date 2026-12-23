using Aw.Sindri.Ui.Phone.Platform;
using LocalAuthentication;

namespace Aw.Sindri.Ui.iOS.Host.Adapters;

/// <summary>Face ID, Touch ID or the phone's passcode. A new context for each question: an old one keeps saying yes.</summary>
internal sealed class OwnerCheck : IAppLock
{
    /// <inheritdoc />
    public bool IsAvailable
    {
        get
        {
            using var context = new LAContext();
            return context.CanEvaluatePolicy(LAPolicy.DeviceOwnerAuthentication, out _);
        }
    }

    /// <inheritdoc />
    public string Name
    {
        get
        {
            using var context = new LAContext();
            return !context.CanEvaluatePolicy(LAPolicy.DeviceOwnerAuthenticationWithBiometrics, out _) ? IAppLock.Passcode : context.BiometryType switch
            {
                LABiometryType.FaceId => "Face ID",
                LABiometryType.TouchId => "Touch ID",
                LABiometryType.OpticId => "Optic ID",
                LABiometryType.None => IAppLock.Passcode,
                _ => IAppLock.Passcode,
            };
        }
    }

    /// <inheritdoc />
    public async Task<bool> Unlock(UnlockMethod method, string reason, CancellationToken cancellationToken)
    {
        using var context = new LAContext();
        // why: with no second button iOS shows no passcode way out of its own; the lock screen has one
        context.LocalizedFallbackTitle = string.Empty;
        await using var stop = cancellationToken.Register(context.Invalidate).ConfigureAwait(true);
        var (passed, _) = await context.EvaluatePolicyAsync(Policy(context, method), reason).ConfigureAwait(true);
        return passed;
    }

    private static LAPolicy Policy(LAContext context, UnlockMethod method) =>
        method == UnlockMethod.Biometrics && context.CanEvaluatePolicy(LAPolicy.DeviceOwnerAuthenticationWithBiometrics, out _)
            ? LAPolicy.DeviceOwnerAuthenticationWithBiometrics
            : LAPolicy.DeviceOwnerAuthentication;
}
