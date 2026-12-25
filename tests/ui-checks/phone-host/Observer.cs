using Aw.RemoteLink.Core;

namespace PhoneHost.Testing;

internal sealed class Observer(Action<string> say) : ILinkObserver
{
    public void Changed(ComputerId computer, LinkState state) => say($"link {state.Phase} {state.Failure}");
}
