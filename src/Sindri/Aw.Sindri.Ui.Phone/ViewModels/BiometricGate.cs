using Aw.Sindri.Ui.Phone.Platform;

namespace Aw.Sindri.Ui.Phone.ViewModels;

internal sealed class BiometricGate(IAppLock owner)
{
    private readonly IAppLock _owner = owner;

    internal string Label => $"Confirm with {_owner.Name}";

    internal string? Guidance => _owner.IsAvailable ? null : "Set a device passcode in Settings to confirm this action.";

    internal async Task<WriteTarget?> Confirm(WriteTarget target, CancellationToken cancellationToken)
    {
        if (!_owner.IsAvailable || cancellationToken.IsCancellationRequested)
        {
            return null;
        }

        var revision = string.IsNullOrEmpty(target.ShortSha) ? string.Empty : $" at {target.ShortSha}";
        var reason = $"{Label} — {target.Summary} ({target.TargetId}{revision})";
        var passed = await _owner.Unlock(UnlockMethod.Biometrics, reason, cancellationToken).ConfigureAwait(true);
        return passed && !cancellationToken.IsCancellationRequested ? target : null;
    }
}
