using Aw.Sindri.Ui.Phone.Platform;

namespace Aw.Sindri.Ui.iOS.Host.Fixtures;

// The sample app's owner check: there is nothing to guard, and "Send answer" asks for one.
internal sealed class YesOwner : IAppLock
{
    public bool IsAvailable => true;

    public string Name => "Touch ID";

    public Task<bool> Unlock(UnlockMethod method, string reason, CancellationToken cancellationToken) => Task.FromResult(true);
}
